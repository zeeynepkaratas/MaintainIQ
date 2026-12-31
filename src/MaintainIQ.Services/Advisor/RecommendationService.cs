using System.Text.Json;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Services.Auditing;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Security;

namespace MaintainIQ.Services.Advisor;

public enum RecommendationDecision
{
    Applied = 1,
    Dismissed = 2,
}

/// <summary>Önerinin son kararı; <see cref="Decision"/> boşsa öneri değerlendirme bekler.</summary>
public sealed record TrackedRecommendation(
    Recommendation Recommendation,
    RecommendationDecision? Decision = null,
    string? DecidedBy = null,
    DateTimeOffset? DecidedAt = null,
    string? Note = null);

public interface IRecommendationService
{
    Task<IReadOnlyList<TrackedRecommendation>> GetAsync(AnalyticsScope scope, CancellationToken cancellationToken = default);
    Task DecideAsync(Recommendation recommendation, RecommendationDecision decision, string note, CancellationToken cancellationToken = default);
}

/// <summary>
/// Advisor önerilerinin kullanıcı kararlarını denetim kaydında tutar (UC-23). Karar
/// <see cref="DecisionValidDays"/> gün geçerlidir; koşul sürüyorsa öneri sonra yeniden açılır.
/// </summary>
public sealed class RecommendationService(
    IMaintenanceAdvisor advisor,
    IServiceDataSessionFactory sessionFactory,
    ICurrentUser currentUser,
    IPermissionService permissions,
    IClock clock) : IRecommendationService
{
    public const int DecisionValidDays = 30;
    private const string EntityName = "AdvisorRecommendation";
    private readonly AuditWriter _audit = new(currentUser);

    public async Task<IReadOnlyList<TrackedRecommendation>> GetAsync(
        AnalyticsScope scope, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageAdvisor);
        var recommendations = await advisor.GetRecommendationsAsync(scope, cancellationToken).ConfigureAwait(false);
        var now = clock.UtcNow;
        var filter = new AuditFilter(now.AddDays(-DecisionValidDays), now.AddMinutes(1), EntityName, MaxRows: 5000);
        var decisions = await ServiceTransaction.RunAsync(
            sessionFactory, session => session.Audit.SearchAsync(filter, cancellationToken), cancellationToken).ConfigureAwait(false);
        var latest = decisions.GroupBy(item => item.EntityId).ToDictionary(group => group.Key, group => group.MaxBy(item => (item.PerformedAt, item.Id))!);
        return recommendations.Select(item =>
            latest.TryGetValue(Key(item), out var entry) && Enum.TryParse<RecommendationDecision>(entry.Action, out var decision)
                ? new TrackedRecommendation(item, decision, entry.PerformedBy, entry.PerformedAt, Note(entry.NewValuesJson))
                : new TrackedRecommendation(item)).ToArray();
    }

    public Task DecideAsync(
        Recommendation recommendation,
        RecommendationDecision decision,
        string note,
        CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageAdvisor);
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 500)
        {
            throw new DomainValidationException("Karar notu zorunludur ve en fazla 500 karakter olabilir.");
        }

        return ServiceTransaction.RunAsync(sessionFactory, session => _audit.WriteAsync(
            session, EntityName, Key(recommendation), decision.ToString(), null,
            new { recommendation.Title, Note = note.Trim() }, clock.UtcNow, cancellationToken), cancellationToken);
    }

    // Aynı kural aynı ekipman/parça/plan için tek öneri sayılır; R2 neden bazlı olduğundan başlık da ayırt eder.
    internal static string Key(Recommendation item)
    {
        var key = $"{item.RuleCode}:E{item.EquipmentId}:P{item.SparePartId}:M{item.MaintenancePlanId}:{item.Title}";
        return key.Length <= 80 ? key : key[..63] + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)))[..16];
    }

    private static string? Note(string? json)
    {
        if (json is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty("note", out var note) ? note.GetString() : null;
    }
}
