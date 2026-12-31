using MaintainIQ.Data.ReadModels;
using MaintainIQ.Data.Repositories;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Security;

namespace MaintainIQ.Services.Analytics;

public sealed record EquipmentCostItem(
    int EquipmentId,
    string Code,
    string Name,
    int ClosedWorkOrders,
    decimal PartsCost,
    decimal LaborCost,
    decimal TotalCost);

public sealed record KpiDashboard(
    AnalyticsScope Scope,
    KpiReport Summary,
    IReadOnlyList<FailureParetoItemDto> FailurePareto,
    IReadOnlyList<MonthlyFailureTrendDto> MonthlyFailureTrend,
    IReadOnlyList<PartConsumptionDto> TopPartConsumption,
    IReadOnlyList<EquipmentCostItem> EquipmentCosts,
    IReadOnlyList<TechnicianWorkloadDto> TechnicianWorkload,
    int CriticalStockCount,
    IReadOnlyList<MonthlyMaintenanceItem> MonthlyMaintenance);

/// <summary>Ay içinde kapatılan iş emirleri ve maliyetleri.</summary>
public sealed record MonthlyMaintenanceItem(
    int Year,
    int Month,
    int PreventiveCount,
    int CorrectiveCount,
    decimal PartsCost,
    decimal LaborCost)
{
    public decimal TotalCost => PartsCost + LaborCost;
}

public sealed record CostAnalysisRow(
    string EquipmentCode,
    string EquipmentName,
    string OrderNumber,
    bool IsPreventive,
    DateTime ClosedOn,
    decimal PartsCost,
    decimal LaborCost)
{
    public decimal TotalCost => PartsCost + LaborCost;
}

public sealed record FailureAnalysisRow(
    string EquipmentCode,
    string EquipmentName,
    string Cause,
    FailureSeverity Severity,
    FailureStatus Status,
    DateTime ReportedOn);

public sealed record AnalysisData(
    IReadOnlyList<CostAnalysisRow> Costs,
    IReadOnlyList<FailureAnalysisRow> Failures);

/// <summary>Oturumdaki kişinin kendi iş emirlerinden hesaplanan özet; maliyet içermez.</summary>
public sealed record OwnWorkSummary(
    int Open,
    int InProgress,
    int WaitingForParts,
    int Overdue,
    int CompletedInPeriod,
    decimal LaborHoursInPeriod)
{
    public static OwnWorkSummary Calculate(
        IReadOnlyList<WorkOrderListItemDto> orders, DateTimeOffset from, DateTimeOffset now)
    {
        var open = orders.Where(x => x.Status is WorkOrderStatus.Assigned or WorkOrderStatus.InProgress or WorkOrderStatus.WaitingForParts).ToArray();
        var done = orders.Where(x => x.Status is WorkOrderStatus.Completed or WorkOrderStatus.Closed && x.CompletedAt >= from && x.CompletedAt <= now).ToArray();
        return new(
            open.Length,
            open.Count(x => x.Status == WorkOrderStatus.InProgress),
            open.Count(x => x.Status == WorkOrderStatus.WaitingForParts),
            open.Count(x => x.PlannedEndAt < now),
            done.Length,
            Math.Round(done.Sum(x => x.LaborMinutes) / 60m, 1));
    }
}

public interface IKpiService
{
    Task<KpiReport> GetSummaryAsync(AnalyticsScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
    Task<KpiDashboard> GetDashboardAsync(AnalyticsScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    Task<AnalysisData> GetAnalysisAsync(AnalyticsScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    /// <summary>Tek ekipmanın (alt ağaç hariç) dönem içinde kapatılan iş emirlerinin parça ve işçilik maliyeti.</summary>
    Task<EquipmentCostItem> GetEquipmentCostAsync(int equipmentId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
}

public sealed class KpiService(
    IReportQueries reports,
    IPermissionService permissions,
    IClock clock,
    KpiOptions options) : IKpiService
{
    private const int TopPartCount = 10;

    public async Task<KpiReport> GetSummaryAsync(
        AnalyticsScope scope,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        var facts = await GetFactsAsync(scope, from, to, cancellationToken).ConfigureAwait(false);
        return KpiCalculator.Calculate(facts, from, to, clock.UtcNow, options);
    }

    public async Task<KpiDashboard> GetDashboardAsync(
        AnalyticsScope scope,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        var facts = await GetFactsAsync(scope, from, to, cancellationToken).ConfigureAwait(false);
        var summary = KpiCalculator.Calculate(facts, from, to, clock.UtcNow, options);
        var pareto = await reports.GetFailureParetoAsync(scope, from, to, cancellationToken).ConfigureAwait(false);
        var trend = await reports.GetMonthlyFailureTrendAsync(scope, from, to, cancellationToken).ConfigureAwait(false);
        var parts = await reports.GetTopPartConsumptionAsync(scope, from, to, TopPartCount, cancellationToken).ConfigureAwait(false);
        var costs = await reports.GetEquipmentCostsAsync(scope, from, to, cancellationToken).ConfigureAwait(false);
        var workload = await reports.GetTechnicianWorkloadAsync(from, to, cancellationToken).ConfigureAwait(false);
        var criticalStock = await reports.GetCriticalStockCountAsync(cancellationToken).ConfigureAwait(false);

        var costItems = costs
            .Select(ToCostItem)
            .OrderByDescending(item => item.TotalCost)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .ToArray();

        return new KpiDashboard(scope, summary, pareto, trend, parts, costItems, workload, criticalStock,
            ByMonth(CostRows(facts, from, to), from, to));
    }

    public async Task<AnalysisData> GetAnalysisAsync(
        AnalyticsScope scope,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        var facts = await GetFactsAsync(scope, from, to, cancellationToken).ConfigureAwait(false);
        var equipment = facts.Equipment.ToDictionary(item => item.Id);
        var failures = facts.Failures
            .Where(item => item.ReportedAt >= from && item.ReportedAt < to && equipment.ContainsKey(item.EquipmentId))
            .Select(item => new FailureAnalysisRow(
                equipment[item.EquipmentId].Code, equipment[item.EquipmentId].Name,
                item.CauseName, item.Severity, item.Status, item.ReportedAt.LocalDateTime))
            .ToArray();
        return new AnalysisData(CostRows(facts, from, to), failures);
    }

    private Task<KpiFactSet> GetFactsAsync(
        AnalyticsScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        permissions.Ensure(Permission.ViewPlantAnalytics);
        ValidatePeriod(from, to);
        return reports.GetKpiFactsAsync(scope, from, to, cancellationToken);
    }

    // Dönem maliyeti, KPI özetindeki tanımla aynıdır: iş emrinin kapatıldığı tarih.
    private CostAnalysisRow[] CostRows(KpiFactSet facts, DateTimeOffset from, DateTimeOffset to)
    {
        var equipment = facts.Equipment.ToDictionary(item => item.Id);
        return facts.WorkOrders
            .Where(item => item.Status == WorkOrderStatus.Closed && item.ClosedAt >= from && item.ClosedAt < to
                && equipment.ContainsKey(item.EquipmentId))
            .Select(item => new CostAnalysisRow(
                equipment[item.EquipmentId].Code, equipment[item.EquipmentId].Name, item.Number, item.IsPreventive,
                item.ClosedAt!.Value.LocalDateTime, item.PartsCost,
                KpiCalculator.WorkOrderCost(0m, item.LaborMinutes, options.HourlyLaborRate)))
            .ToArray();
    }

    /// <summary>Boş aylar sıfırla gösterilir; grafik ve raporda ay atlanmaz.</summary>
    public static IReadOnlyList<MonthlyMaintenanceItem> ByMonth(
        IReadOnlyList<CostAnalysisRow> rows, DateTimeOffset from, DateTimeOffset to)
    {
        var byMonth = rows.ToLookup(row => (row.ClosedOn.Year, row.ClosedOn.Month));
        var first = from.LocalDateTime;
        var last = to.AddTicks(-1).LocalDateTime;
        var result = new List<MonthlyMaintenanceItem>();
        for (var month = new DateTime(first.Year, first.Month, 1); month <= last; month = month.AddMonths(1))
        {
            var items = byMonth[(month.Year, month.Month)].ToArray();
            result.Add(new(month.Year, month.Month,
                items.Count(x => x.IsPreventive), items.Count(x => !x.IsPreventive),
                items.Sum(x => x.PartsCost), items.Sum(x => x.LaborCost)));
        }

        return result;
    }

    public async Task<EquipmentCostItem> GetEquipmentCostAsync(
        int equipmentId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ViewPlantAnalytics);
        ValidatePeriod(from, to);
        var costs = await reports.GetEquipmentCostsAsync(
            AnalyticsScope.Single(equipmentId), from, to, cancellationToken).ConfigureAwait(false);
        return costs.Select(ToCostItem).SingleOrDefault()
            ?? throw new EntityNotFoundException(nameof(Domain.Entities.Equipment), equipmentId);
    }

    private EquipmentCostItem ToCostItem(EquipmentCostDto cost)
    {
        var labor = KpiCalculator.WorkOrderCost(0m, cost.LaborMinutes, options.HourlyLaborRate);
        return new EquipmentCostItem(
            cost.EquipmentId, cost.Code, cost.Name, cost.ClosedWorkOrders,
            cost.PartsCost, labor, cost.PartsCost + labor);
    }

    private static void ValidatePeriod(DateTimeOffset from, DateTimeOffset to)
    {
        if (to <= from)
        {
            throw new Domain.Common.DomainValidationException("Dönem bitişi başlangıçtan sonra olmalıdır.");
        }
    }
}
