using System.ComponentModel;
using DevExpress.Data.PivotGrid;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraPivotGrid;
using DevExpress.XtraTab;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Services.Analytics;
using MaintainIQ.Services.Equipment;

namespace MaintainIQ.UI;

internal sealed class AnalysisPresenter(IKpiService kpi, IEquipmentService equipment, KpiOptions options)
{
    public string Currency => options.Currency;
    public Task<IReadOnlyList<EquipmentTreeItemDto>> EquipmentAsync() => equipment.GetTreeAsync();
    public Task<KpiReport> SummaryAsync(int? root, DateTime from, DateTime to) => kpi.GetSummaryAsync(Scope(root), new(from), new(to.AddDays(1)));
    public Task<AnalysisData> DataAsync(int? root, DateTime from, DateTime to) => kpi.GetAnalysisAsync(Scope(root), new(from), new(to.AddDays(1)));
    private static AnalyticsScope Scope(int? root) => root is int id ? AnalyticsScope.Subtree(id) : AnalyticsScope.Plant;
}

internal sealed class AnalysisForm : ModuleForm
{
    private readonly AnalysisPresenter _presenter;
    private readonly PivotGridControl _costs = Pivot();
    private readonly PivotGridControl _failures = Pivot();
    private readonly XtraTabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly DateEdit _from = FilterBar.Date(DateTime.Today.AddMonths(-12).AddDays(1));
    private readonly DateEdit _to = FilterBar.Date(DateTime.Today);
    private readonly LookUpEdit _equipment = UiEditors.Lookup([], 0, "Tüm tesis");

    public AnalysisForm(AnalysisPresenter presenter)
    {
        _presenter = presenter;
        Text = "Analiz";
        Heading.Title = "Maliyet ve arıza analizi";
        Heading.Subtitle = "Alanları satır, sütun ve filtre bölgelerine sürükleyerek kendi kırılımınızı oluşturun.";
        Field(_costs, nameof(CostAnalysisRow.EquipmentName), "Ekipman", PivotArea.RowArea);
        Field(_costs, nameof(CostAnalysisRow.ClosedOn), "Yıl", PivotArea.ColumnArea, PivotGroupInterval.DateYear);
        Field(_costs, nameof(CostAnalysisRow.ClosedOn), "Ay", PivotArea.ColumnArea, PivotGroupInterval.DateMonth);
        var kind = Field(_costs, nameof(CostAnalysisRow.IsPreventive), "Bakım türü", PivotArea.FilterArea);
        _costs.FieldValueDisplayText += (_, e) => { if (e.Field == kind && e.Value is bool preventive) e.DisplayText = preventive ? "Planlı" : "Düzeltici"; };
        Number(_costs, nameof(CostAnalysisRow.PartsCost), $"Parça ({presenter.Currency})");
        Number(_costs, nameof(CostAnalysisRow.LaborCost), $"İşçilik ({presenter.Currency})");
        Number(_costs, nameof(CostAnalysisRow.TotalCost), $"Toplam ({presenter.Currency})");
        Field(_failures, nameof(FailureAnalysisRow.EquipmentName), "Ekipman", PivotArea.RowArea);
        Field(_failures, nameof(FailureAnalysisRow.Cause), "Neden", PivotArea.ColumnArea);
        Field(_failures, nameof(FailureAnalysisRow.ReportedOn), "Yıl", PivotArea.FilterArea, PivotGroupInterval.DateYear);
        Field(_failures, nameof(FailureAnalysisRow.ReportedOn), "Ay", PivotArea.FilterArea, PivotGroupInterval.DateMonth);
        var severity = Field(_failures, nameof(FailureAnalysisRow.Severity), "Ciddiyet", PivotArea.FilterArea);
        var status = Field(_failures, nameof(FailureAnalysisRow.Status), "Durum", PivotArea.FilterArea);
        _failures.FieldValueDisplayText += (_, e) =>
        {
            if (e.Field == severity && e.Value is Domain.Enums.FailureSeverity s) e.DisplayText = UiLabels.Severity(s);
            if (e.Field == status && e.Value is Domain.Enums.FailureStatus f) e.DisplayText = UiLabels.Failure(f);
        };
        var count = Field(_failures, nameof(FailureAnalysisRow.EquipmentCode), "Arıza sayısı", PivotArea.DataArea);
        count.SummaryType = PivotSummaryType.Count;
        foreach (var (caption, pivot) in new[] { ("Maliyet", _costs), ("Arızalar", _failures) })
        {
            var page = new XtraTabPage { Text = caption };
            page.Controls.Add(pivot);
            _tabs.TabPages.Add(page);
        }
        Controls.Add(_tabs);
        var filters = new FilterBar().Field("Başlangıç", _from, 125).Field("Bitiş", _to, 125).Field("Ekipman ve alt ekipmanları", _equipment, 260);
        filters.Button("Uygula", true).Click += async (_, _) => await ExecuteAsync(ReloadAsync);
        Controls.Add(filters);
        Controls.SetChildIndex(filters, Controls.GetChildIndex(Toolbar));
        _tabs.BringToFront();
        Action("Yenile (F5)", ReloadAsync);
        Action("Dışa aktar", () =>
        {
            var (pivot, name) = _tabs.SelectedTabPageIndex == 0 ? (_costs, "Maliyet") : (_failures, "Ariza");
            if (GridExport.Prompt(this, "MaintainIQ-" + name + "Analizi", pivot)) Status.Text = "Analiz dışa aktarıldı.";
            return Task.CompletedTask;
        });
    }

    protected override async Task LoadAsync()
    {
        if (_from.DateTime.Date > _to.DateTime.Date) throw new Domain.Common.DomainValidationException("Başlangıç tarihi bitiş tarihinden sonra olamaz.");
        var tree = await _presenter.EquipmentAsync();
        if (IsDisposed) return;
        UiEditors.Fill(_equipment, tree.Select(x => new Option<int>(x.Id, $"{x.Code} • {x.Name}")).Prepend(new Option<int>(0, "Tüm tesis")));
        var root = _equipment.Id() is var id && id > 0 ? id : (int?)null;
        var summary = await _presenter.SummaryAsync(root, _from.DateTime.Date, _to.DateTime.Date);
        var data = await _presenter.DataAsync(root, _from.DateTime.Date, _to.DateTime.Date);
        if (IsDisposed) return;
        Metrics.Set(KpiCards(summary));
        _costs.DataSource = data.Costs;
        _failures.DataSource = data.Failures;
        foreach (var pivot in new[] { _costs, _failures }) pivot.BestFit();
        ShowEmpty(data.Costs.Count == 0 && data.Failures.Count == 0, "Bu dönemde veri yok", "Tarih aralığını genişletin veya başka bir ekipman seçin.");
        Status.Text = $"{data.Costs.Count} kapatılmış iş emri • {data.Failures.Count} arıza • Maliyet kapanış tarihine göredir.";
    }

    /// <summary>Ek E kuralı: veri yoksa sıfır değil "Veri yok" gösterilir.</summary>
    internal static Metric[] KpiCards(KpiReport x) =>
    [
        new("MTTR", x.MttrHours is { } mttr ? $"{mttr:0.#} sa" : "Veri yok", "Ortalama onarım süresi", UiColors.Teal),
        new("MTBF", x.IsFailureFree ? "Arızasız" : x.MtbfHours is { } mtbf ? $"{mtbf:N0} sa" : "Veri yok", "Arızalar arası ortalama süre", UiColors.Teal),
        new("KULLANILABİLİRLİK", x.AvailabilityPercent is { } a ? $"%{a:0.##}" : "Veri yok", "Ekipmanların çalışır kalma oranı", UiColors.Teal),
        new("PM UYUMU", x.PmCompliancePercent is { } pm ? $"%{pm:0.#}" : "Veri yok", $"{x.PmOnTimeCount} / {x.PmDueCount} bakım zamanında", UiColors.Amber),
        new("TOPLAM MALİYET", $"{x.TotalCost:N0}", $"{x.Currency} • kapatılan iş emirleri", UiColors.Amber)
    ];

    private static PivotGridControl Pivot()
    {
        var pivot = new PivotGridControl { Dock = DockStyle.Fill };
        pivot.OptionsView.ShowFilterHeaders = true;
        pivot.OptionsData.DataProcessingEngine = PivotDataProcessingEngine.Optimized;
        pivot.Appearance.FieldHeader.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        pivot.Appearance.Cell.Font = pivot.Appearance.FieldValue.Font = new Font("Segoe UI", 10);
        return pivot;
    }

    private static PivotGridField Field(PivotGridControl pivot, string name, string caption, PivotArea area, PivotGroupInterval interval = PivotGroupInterval.Default)
    {
        var field = new PivotGridField(name, area) { Caption = caption, GroupInterval = interval, Name = $"{pivot.Fields.Count}_{name}" };
        pivot.Fields.Add(field);
        return field;
    }

    private static void Number(PivotGridControl pivot, string name, string caption)
    {
        var field = Field(pivot, name, caption, PivotArea.DataArea);
        field.Width = 120;
        field.CellFormat.FormatType = FormatType.Numeric;
        field.CellFormat.FormatString = "N2";
    }
}
