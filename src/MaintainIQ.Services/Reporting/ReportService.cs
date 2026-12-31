using MaintainIQ.Data.ReadModels;
using MaintainIQ.Data.Repositories;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Analytics;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Qr;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.WorkOrders;

namespace MaintainIQ.Services.Reporting;

public enum ReportKind
{
    WorkOrderForm = 1,
    MonthlyCost = 2,
    Failures = 3,
    MaintenancePlans = 4,
    Stock = 5,
    TechnicianWorkload = 6,
}

public sealed record ReportRequest(
    ReportKind Kind,
    DateOnly From,
    DateOnly To,
    int? EquipmentId = null,
    FailureStatus? FailureStatus = null);

public enum ReportColumnKind
{
    Text,
    Number,
    Money,
    Date,
}

/// <param name="Weight">Sütunun sayfa genişliğindeki göreli payı.</param>
public sealed record ReportColumn(string Caption, ReportColumnKind Kind = ReportColumnKind.Text, int Weight = 10);

/// <summary>Görünümden bağımsız rapor: UI yalnızca çizer, hesap ve metin burada üretilir.</summary>
public sealed record ReportTable(
    string Title,
    string Scope,
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<object?[]> Rows,
    string Summary);

public sealed record WorkOrderForm(WorkOrderDetail Detail, QrLabel Label, decimal PartsCost, decimal LaborCost, string Currency)
{
    public decimal TotalCost => PartsCost + LaborCost;
}

public interface IReportService
{
    Task<ReportTable> BuildAsync(ReportRequest request, CancellationToken cancellationToken = default);
    Task<WorkOrderForm> BuildWorkOrderFormAsync(int workOrderId, CancellationToken cancellationToken = default);
}

/// <summary>Altı raporun verisi (UC-20). Rapor yetkisi tesis geneli analiz yetkisidir.</summary>
public sealed class ReportService(
    IServiceDataSessionFactory sessionFactory,
    IPermissionService permissions,
    IClock clock,
    IReportQueries queries,
    IKpiService kpi,
    IFailureService failures,
    IWorkOrderService workOrders,
    IQrService qr,
    KpiOptions options) : IReportService
{
    private static readonly System.Globalization.CultureInfo Turkish = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    public async Task<ReportTable> BuildAsync(ReportRequest request, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ViewPlantAnalytics);
        if (request.From > request.To)
        {
            throw new DomainValidationException("Başlangıç tarihi bitiş tarihinden sonra olamaz.");
        }

        return request.Kind switch
        {
            ReportKind.MonthlyCost => await MonthlyCostAsync(request, cancellationToken).ConfigureAwait(false),
            ReportKind.Failures => await FailuresAsync(request, cancellationToken).ConfigureAwait(false),
            ReportKind.MaintenancePlans => await PlansAsync(request, cancellationToken).ConfigureAwait(false),
            ReportKind.Stock => await StockAsync(cancellationToken).ConfigureAwait(false),
            ReportKind.TechnicianWorkload => await WorkloadAsync(request, cancellationToken).ConfigureAwait(false),
            _ => throw new DomainValidationException("İş emri formu için bir iş emri seçilmelidir."),
        };
    }

    public async Task<WorkOrderForm> BuildWorkOrderFormAsync(int workOrderId, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ViewPlantAnalytics);
        var detail = await workOrders.GetDetailAsync(workOrderId, cancellationToken).ConfigureAwait(false);
        var label = await qr.CreateLabelAsync(detail.Order.EquipmentId, cancellationToken).ConfigureAwait(false);
        return new WorkOrderForm(
            detail, label,
            detail.Parts.Sum(part => part.Quantity * part.UnitCost),
            KpiCalculator.WorkOrderCost(0m, detail.Order.LaborMinutes, options.HourlyLaborRate),
            options.Currency);
    }

    private async Task<ReportTable> MonthlyCostAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var (from, to) = Period(request);
        var scope = request.EquipmentId is int id ? AnalyticsScope.Subtree(id) : AnalyticsScope.Plant;
        var data = await kpi.GetAnalysisAsync(scope, from, to, cancellationToken).ConfigureAwait(false);
        var months = KpiService.ByMonth(data.Costs, from, to);
        return new ReportTable(
            "Aylık bakım maliyeti",
            await ScopeTextAsync(request, cancellationToken).ConfigureAwait(false),
            [new("Ay", Weight: 16), new("Planlı iş", ReportColumnKind.Number), new("Düzeltici iş", ReportColumnKind.Number),
             new($"Parça ({options.Currency})", ReportColumnKind.Money, 14), new($"İşçilik ({options.Currency})", ReportColumnKind.Money, 14),
             new($"Toplam ({options.Currency})", ReportColumnKind.Money, 14)],
            months.Select(month => new object?[]
            {
                new DateTime(month.Year, month.Month, 1).ToString("MMMM yyyy", Turkish),
                month.PreventiveCount, month.CorrectiveCount, month.PartsCost, month.LaborCost, month.TotalCost,
            }).ToArray(),
            $"{data.Costs.Count} kapatılmış iş emri • Toplam {months.Sum(x => x.TotalCost).ToString("N2", Turkish)} {options.Currency}. " +
            $"İşçilik saati {options.HourlyLaborRate.ToString("N2", Turkish)} {options.Currency} üzerinden hesaplanır.");
    }

    private async Task<ReportTable> FailuresAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var rows = await failures.SearchAsync(
            new FailureFilter(request.From, request.To, request.EquipmentId, true, null, request.FailureStatus),
            cancellationToken).ConfigureAwait(false);
        var top = rows.GroupBy(row => row.CauseName).OrderByDescending(group => group.Count()).ThenBy(group => group.Key).FirstOrDefault();
        return new ReportTable(
            "Arıza raporu",
            await ScopeTextAsync(request, cancellationToken).ConfigureAwait(false),
            [new("Tarih", ReportColumnKind.Date, 13), new("Ekipman", Weight: 20), new("Neden", Weight: 15), new("Ciddiyet", Weight: 9),
             new("Durum", Weight: 11), new("Açıklama", Weight: 28), new("İş emri", Weight: 18)],
            rows.OrderBy(row => row.ReportedAt).Select(row => new object?[]
            {
                row.ReportedAt.LocalDateTime, row.EquipmentName, row.CauseName, ReportText.Severity(row.Severity),
                ReportText.Failure(row.Status), row.Description, row.WorkOrderNumber ?? "—",
            }).ToArray(),
            $"{rows.Count} arıza • {rows.Count(row => row.Severity == FailureSeverity.Critical)} kritik" +
            (top is null ? "" : $" • En sık neden: {top.Key} ({top.Count()})"));
    }

    private async Task<ReportTable> PlansAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var (plans, tree) = await ServiceTransaction.RunAsync(sessionFactory, async session =>
            (await session.MaintenancePlans.GetAllAsync(cancellationToken).ConfigureAwait(false),
             await session.Equipment.GetTreeAsync(cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
        var equipment = tree.ToDictionary(item => item.Id);
        var scope = Subtree(tree, request.EquipmentId);
        var today = DateOnly.FromDateTime(clock.UtcNow.LocalDateTime);
        var selected = plans
            .Where(plan => plan.IsActive && scope.Contains(plan.EquipmentId))
            .Where(plan => plan.PeriodUnit == MaintenancePeriodUnit.WorkingHour || plan.NextDueDate <= request.To)
            .OrderBy(plan => plan.NextDueDate).ToArray();
        return new ReportTable(
            "Bakım planı durumu",
            $"Vadesi {request.To.ToString("dd.MM.yyyy", Turkish)} tarihine kadar dolan ve çalışma saatine bağlı aktif planlar",
            [new("Ekipman", Weight: 22), new("Plan", Weight: 26), new("Periyot", Weight: 12), new("Sonraki vade", Weight: 14),
             new("Son bakım", ReportColumnKind.Date, 12), new("Durum", Weight: 12)],
            selected.Select(plan => new object?[]
            {
                equipment[plan.EquipmentId].Name, plan.Name, $"{plan.PeriodValue} {ReportText.Period(plan.PeriodUnit)}",
                plan.PeriodUnit == MaintenancePeriodUnit.WorkingHour
                    ? $"{plan.NextDueOperatingHours?.ToString("N0", Turkish)} saat"
                    : plan.NextDueDate.ToString("dd.MM.yyyy", Turkish),
                plan.LastDoneAt?.LocalDateTime, plan.IsDue(today) ? "Vadesi geldi" : "Planlı",
            }).ToArray(),
            $"{selected.Length} plan • {selected.Count(plan => plan.IsDue(today))} planın vadesi geldi");
    }

    private async Task<ReportTable> StockAsync(CancellationToken cancellationToken)
    {
        var (parts, suppliers) = await ServiceTransaction.RunAsync(sessionFactory, async session =>
            (await session.SpareParts.GetAllAsync(cancellationToken).ConfigureAwait(false),
             await session.Suppliers.GetAllAsync(cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
        var names = suppliers.ToDictionary(supplier => supplier.Id, supplier => supplier.Name);
        var totals = parts.GroupBy(part => part.UnitCost.Currency).OrderBy(group => group.Key)
            .Select(group => $"{group.Sum(part => part.StockQuantity * part.UnitCost.Amount).ToString("N2", Turkish)} {group.Key}");
        return new ReportTable(
            "Stok durumu",
            $"{clock.UtcNow.LocalDateTime.ToString("dd.MM.yyyy HH:mm", Turkish)} itibarıyla tüm yedek parçalar",
            [new("Kod", Weight: 12), new("Parça", Weight: 26), new("Tedarikçi", Weight: 18), new("Stok", ReportColumnKind.Money),
             new("Minimum", ReportColumnKind.Money), new("Birim maliyet", ReportColumnKind.Money, 13), new("Para birimi", Weight: 9), new("Durum", Weight: 13)],
            parts.OrderByDescending(part => part.IsBelowMinimum).ThenBy(part => part.Code, StringComparer.Ordinal).Select(part => new object?[]
            {
                part.Code, part.Name, part.SupplierId is int id ? names.GetValueOrDefault(id, "—") : "—",
                part.StockQuantity, part.MinimumStock, part.UnitCost.Amount, part.UnitCost.Currency,
                part.IsBelowMinimum ? "Minimum altında" : "Yeterli",
            }).ToArray(),
            $"{parts.Count} parça • {parts.Count(part => part.IsBelowMinimum)} parça minimum altında" +
            (parts.Count == 0 ? "" : $" • Stok değeri {string.Join(" + ", totals)}"));
    }

    private async Task<ReportTable> WorkloadAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var (from, to) = Period(request);
        var rows = await queries.GetTechnicianWorkloadAsync(from, to, cancellationToken).ConfigureAwait(false);
        return new ReportTable(
            "Teknisyen iş yükü",
            PeriodText(request),
            [new("Teknisyen", Weight: 30), new("Açık iş emri", ReportColumnKind.Number, 14),
             new("Tamamlanan", ReportColumnKind.Number, 14), new("İşçilik (saat)", ReportColumnKind.Money, 14)],
            rows.Select(row => new object?[] { row.FullName, row.OpenWorkOrders, row.CompletedInPeriod, row.LaborHoursInPeriod }).ToArray(),
            $"{rows.Count} aktif teknisyen • {rows.Sum(row => row.OpenWorkOrders)} açık iş • {rows.Sum(row => row.LaborHoursInPeriod).ToString("N1", Turkish)} saat işçilik");
    }

    private async Task<string> ScopeTextAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        if (request.EquipmentId is not int id)
        {
            return $"{PeriodText(request)} • Tüm tesis";
        }

        var equipment = await ServiceTransaction.RunAsync(
            sessionFactory, session => session.Equipment.GetByIdAsync(id, cancellationToken), cancellationToken).ConfigureAwait(false)
            ?? throw new EntityNotFoundException(nameof(Domain.Entities.Equipment), id);
        return $"{PeriodText(request)} • {equipment.Name} ve alt ekipmanları";
    }

    private static string PeriodText(ReportRequest request) =>
        $"{request.From.ToString("dd.MM.yyyy", Turkish)} – {request.To.ToString("dd.MM.yyyy", Turkish)}";

    private static (DateTimeOffset From, DateTimeOffset To) Period(ReportRequest request) =>
        (new DateTimeOffset(request.From.ToDateTime(TimeOnly.MinValue)), new DateTimeOffset(request.To.AddDays(1).ToDateTime(TimeOnly.MinValue)));

    private static HashSet<int> Subtree(IReadOnlyList<EquipmentTreeItemDto> tree, int? root)
    {
        if (root is not int id)
        {
            return tree.Select(item => item.Id).ToHashSet();
        }

        var children = tree.Where(item => item.ParentId.HasValue).ToLookup(item => item.ParentId!.Value, item => item.Id);
        var result = new HashSet<int>();
        var pending = new Queue<int>([id]);
        while (pending.TryDequeue(out var current))
        {
            if (result.Add(current))
            {
                foreach (var child in children[current])
                {
                    pending.Enqueue(child);
                }
            }
        }

        return result;
    }
}

/// <summary>Rapor metinleri. Ekran etiketleri de aynı sözcükleri kullanır.</summary>
public static class ReportText
{
    public static string Severity(FailureSeverity value) => value switch
    {
        FailureSeverity.Low => "Düşük", FailureSeverity.Medium => "Orta", FailureSeverity.High => "Yüksek", _ => "Kritik",
    };

    public static string Failure(FailureStatus value) => value switch
    {
        FailureStatus.Open => "Açık", FailureStatus.InReview => "İncelemede", FailureStatus.Resolved => "Çözüldü", _ => "İptal",
    };

    public static string Period(MaintenancePeriodUnit value) => value switch
    {
        MaintenancePeriodUnit.Day => "gün", MaintenancePeriodUnit.Week => "hafta", MaintenancePeriodUnit.Month => "ay",
        MaintenancePeriodUnit.Year => "yıl", _ => "çalışma saati",
    };
}
