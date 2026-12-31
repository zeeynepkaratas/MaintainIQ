using System.ComponentModel;
using DevExpress.XtraGrid.Views.Grid;
using MaintainIQ.Domain.Entities;

namespace MaintainIQ.UI;

// Tarihler metin değil DateTime olarak bağlanır; sıralama, filtre ve Excel çıktısı doğru çalışır.
internal sealed class PlanGridRow(MaintenancePlan plan, string equipment)
{
    [Browsable(false)] public MaintenancePlan Plan => plan;
    [Browsable(false)] public int Id => plan.Id;
    [Browsable(false)] public bool IsDue => plan.IsDue(DateOnly.FromDateTime(DateTime.Today));
    [DisplayName("Ekipman")] public string Equipment => equipment;
    [DisplayName("Plan")] public string Name => plan.Name;
    [DisplayName("Durum")] public string State => plan.IsActive ? "Aktif" : "Pasif";
    [DisplayName("Vade durumu")] public string Due => !plan.IsActive ? "—" : IsDue ? "Vadesi geldi" : "Planlı";
    [DisplayName("Öncelik")] public string Priority => UiLabels.Priority(plan.Priority);
    [DisplayName("Periyot")] public string Period => $"{plan.PeriodValue} {UiLabels.Period(plan.PeriodUnit)}";
    [DisplayName("Sonraki vade")] public DateTime NextDue => plan.NextDueDate.ToDateTime(TimeOnly.MinValue);
    [DisplayName("Sayaç")] public decimal OperatingHours => plan.RecordedOperatingHours;
    [DisplayName("Sonraki saat")] public decimal? NextDueHours => plan.NextDueOperatingHours;
    [DisplayName("Son bakım")] public DateTime? LastDone => plan.LastDoneAt?.LocalDateTime;

    public static void Columns(GridView view)
    {
        foreach (var (field, width) in new[]
        {
            (nameof(Equipment), 200), (nameof(Name), 250), (nameof(State), 85), (nameof(Due), 125), (nameof(Priority), 100),
            (nameof(Period), 120), (nameof(NextDue), 110), (nameof(OperatingHours), 80), (nameof(NextDueHours), 105)
        }) view.Columns[field].Width = width;
        view.Columns[nameof(LastDone)].Visible = false;
        foreach (var field in new[] { nameof(NextDue), nameof(LastDone) }) view.Columns[field].DisplayFormat.FormatString = "dd.MM.yyyy";
    }
}
