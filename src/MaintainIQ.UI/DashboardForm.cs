using System.ComponentModel;
using System.Globalization;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Advisor;
using MaintainIQ.Services.Analytics;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Inventory;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.WorkOrders;

namespace MaintainIQ.UI;

internal sealed class DashboardPresenter(IKpiService kpi, IWorkOrderService orders, IFailureService failures, IMaintenancePlanService plans,
    IEquipmentService equipment, IInventoryService inventory, IRecommendationService advisor, IPermissionService permissions, ICurrentUser user)
{
    public string Username => user.Username;
    public bool OnlyOwn => user.Role == UserRole.Technician;
    public bool SeesPlant => permissions.HasPermission(Permission.ViewPlantAnalytics);
    public bool SeesStock => permissions.HasPermission(Permission.ManageInventory);
    public bool SeesAdvisor => permissions.HasPermission(Permission.ManageAdvisor);
    public bool CanReport => permissions.HasPermission(Permission.ReportFailure);
    public bool CanPlan => permissions.HasPermission(Permission.ManageMaintenancePlan);
    public Task<IReadOnlyList<EquipmentTreeItemDto>> EquipmentAsync() => equipment.GetTreeAsync();
    public Task<KpiDashboard> KpiAsync(int? root, DateTime from, DateTime to) =>
        kpi.GetDashboardAsync(root is int id ? AnalyticsScope.Subtree(id) : AnalyticsScope.Plant, new(from), new(to.AddDays(1)));
    public Task<IReadOnlyList<WorkOrderListItemDto>> OrdersAsync() => orders.GetListAsync(new WorkOrderFilter(OpenOnly: !OnlyOwn));
    public Task<IReadOnlyList<FailureListItemDto>> FailuresAsync() => failures.GetListAsync();
    public Task<IReadOnlyList<MaintenancePlan>> PlansAsync() => plans.GetAllAsync();
    public Task<IReadOnlyList<SparePart>> StockAlertsAsync() => inventory.GetBelowMinimumAsync();
    public async Task<IReadOnlyList<TrackedRecommendation>> AdviceAsync() =>
        (await advisor.GetAsync(AnalyticsScope.Plant)).Where(x => x.Decision is null).OrderByDescending(x => x.Recommendation.Severity).ToArray();
}

/// <summary>Ana sayfa. Her kart kendi verisini yükler; birinin hatası diğerlerini engellemez.</summary>
internal sealed class DashboardForm : ModuleForm
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");
    private readonly DashboardPresenter _presenter;
    private readonly DateEdit _from = FilterBar.Date(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-5));
    private readonly DateEdit _to = FilterBar.Date(DateTime.Today);
    private readonly LookUpEdit _equipment = UiEditors.Lookup([], 0, "Tüm tesis");
    private readonly ChartControl _trend = UiCharts.Create(), _mix = UiCharts.Create(), _availability = UiCharts.Create(), _compliance = UiCharts.Create(),
        _pareto = UiCharts.Create(), _cost = UiCharts.Create(), _status = UiCharts.Create();
    private readonly ListGrid _orders = WorkOrderRow.Marks(new ListGrid(compact: true));
    private readonly ListGrid _failures = new ListGrid(compact: true).Mark<FailureLine>(nameof(FailureLine.Severity), x => UiColors.Of(x.Item.Severity));
    private readonly ListGrid _plans = new ListGrid(compact: true).Mark<PlanLine>(nameof(PlanLine.Due), x => x.IsDue ? UiColors.Red : UiColors.Of(x.Plan.Priority));
    private readonly ListGrid _stock = new ListGrid(compact: true).Mark<StockLine>(nameof(StockLine.Part), _ => UiColors.Red);
    private readonly ListGrid _advice = new ListGrid(compact: true).Mark<AdviceLine>(nameof(AdviceLine.Severity), x => AdvisorRow.Color(x.Item.Recommendation.Severity));
    private readonly DevExpress.XtraEditors.Controls.CalendarControl _calendar = new() { Dock = DockStyle.Top, AutoSize = false, Height = 262, ShowClearButton = false, ShowTodayButton = false };
    private readonly ListGrid _day = new(compact: true);
    private readonly Dictionary<Control, Card> _cards = [];
    private readonly TableLayoutPanel _layout = new() { Dock = DockStyle.Top, ColumnCount = 12, BackColor = UiColors.Canvas, Padding = new Padding(17, 0, 17, 10) };
    private ILookup<DateTime, CalendarItem> _days = Array.Empty<CalendarItem>().ToLookup(x => x.Start.Date);

    public DashboardForm(DashboardPresenter presenter, Navigator navigator)
    {
        _presenter = presenter;
        Text = "Genel bakış";
        Heading.Eyebrow = "ÇALIŞMA ALANI / GENEL BAKIŞ";
        Heading.Title = presenter.OnlyOwn ? "İş günüm" : "Bakım operasyon merkezi";
        Heading.Subtitle = presenter.OnlyOwn
            ? $"Merhaba {presenter.Username}. Size atanan işler, planınız ve dikkat isteyen ekipmanlar."
            : $"Merhaba {presenter.Username}. Tesisin güncel durumu, öncelikli işler ve yaklaşan bakımlar.";
        for (var i = 0; i < 12; i++) _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 12));
        BuildCards();
        var scroll = new XtraScrollableControl { Dock = DockStyle.Fill, BackColor = UiColors.Canvas };
        scroll.Controls.Add(_layout);
        Controls.Add(scroll);
        if (presenter.SeesPlant)
        {
            var filters = new FilterBar().Field("Başlangıç", _from, 125).Field("Bitiş", _to, 125).Field("Ekipman ve alt ekipmanları", _equipment, 260);
            filters.Button("Uygula", true).Click += async (_, _) => await ExecuteAsync(ReloadAsync);
            Controls.Add(filters);
            Controls.SetChildIndex(filters, Controls.GetChildIndex(Toolbar));
        }
        scroll.BringToFront();
        void Link(string text, string icon, Action open, bool visible = true, bool primary = false) =>
            Action(text, () => { open(); return Task.CompletedTask; }, visible, icon, primary);
        Link("Arıza bildir", "add", navigator.Create<FailureForm>, presenter.CanReport, true);
        Link(presenter.OnlyOwn ? "İş emirlerim" : "İş emirleri", "workorder", () => navigator.Open<WorkOrderForm>());
        Link("Yeni bakım planı", "plan", navigator.Create<MaintenancePlanForm>, presenter.CanPlan);
        Link("Stok", "stock", () => navigator.Open<InventoryForm>(), presenter.SeesStock);
        Link("Rapor al", "report", () => navigator.Open<ReportForm>(), presenter.SeesPlant);
        Action("Yenile (F5)", ReloadAsync);
        _orders.RowOpened += (_, row) => navigator.Open<WorkOrderForm>(((WorkOrderRow)row).Id);
        _failures.RowOpened += (_, row) => navigator.Open<FailureForm>(((FailureLine)row).Item.Id);
        _plans.RowOpened += (_, row) => navigator.Open<MaintenancePlanForm>(((PlanLine)row).Plan.Id);
        _stock.RowOpened += (_, row) => navigator.Open<InventoryForm>(((StockLine)row).Id);
        _advice.RowOpened += (_, _) => navigator.Open<AdvisorForm>();
        _day.RowOpened += (_, row) => { if (((DayLine)row).Item is { IsPlan: false } item) navigator.Open<WorkOrderForm>(item.RecordId); else navigator.Open<MaintenancePlanForm>(((DayLine)row).Item.RecordId); };
        _calendar.CustomDrawDayNumberCell += (_, e) =>
        {
            if (!_days.Contains(e.Date.Date) || e.Date.Date == _calendar.DateTime.Date) return;
            e.Style.FontStyleDelta = FontStyle.Bold;
            e.Style.ForeColor = _days[e.Date.Date].Any(x => x.Priority == Priority.Critical) ? UiColors.Red : UiColors.Teal;
        };
        _calendar.DateTimeChanged += (_, _) => ShowDay();
    }

    private void BuildCards()
    {
        var row = 0;
        void Row(int height, params (Control Content, string Title, string Subtitle, int Span)[] cards)
        {
            _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            var column = 0;
            foreach (var (content, title, subtitle, span) in cards)
            {
                var card = new Card(title, subtitle, content);
                _cards[content] = card;
                _layout.Controls.Add(card, column, row);
                _layout.SetColumnSpan(card, span);
                column += span;
            }
            _layout.RowCount = ++row;
            _layout.Height += height;
        }
        _layout.Height = _layout.Padding.Vertical;
        var agenda = new Panel();
        agenda.Controls.Add(_day);
        agenda.Controls.Add(_calendar);
        const string open = "Çift tıklayınca kayıt açılır";
        Row(430, (_orders, _presenter.OnlyOwn ? "Açık işlerim" : "Açık iş emirleri", "Önceliğe göre • " + open, 8), (agenda, "Bakım takvimi", "Renkli günlerde iş veya bakım var", 4));
        if (_presenter.SeesPlant)
        {
            Row(300, (_trend, "Aylık arıza sayısı", "Bildirim ayına göre ve üç aylık ortalama", 5), (_mix, "Planlı ve düzeltici bakım", "Ay içinde kapatılan iş emri sayısı", 3),
                (_availability, "Kullanılabilirlik", "Çalışır kalma oranı", 2), (_compliance, "PM uyumu", "Zamanında bakım", 2));
            Row(300, (_pareto, "Arıza nedenleri", "En sık nedenler ve toplam içindeki payları", 4), (_cost, "Bakım maliyeti", "Kapatılan iş emirleri, aylık", 5), (_status, "İş emri durumu", "Açık iş emirleri", 3));
        }
        if (_presenter.SeesStock && _presenter.SeesAdvisor)
        {
            Row(290, (_failures, "Kritik arızalar", "Açık, yüksek ve kritik • " + open, 6), (_plans, "Yaklaşan bakımlar", "Gecikenler ve 30 gün • " + open, 6));
            Row(290, (_stock, "Stok uyarıları", "Minimum altındaki parçalar • " + open, 5), (_advice, "Advisor önerileri", "Karar bekleyenler • " + open, 7));
        }
        else Row(290, (_failures, "Kritik arızalar", "Açık, yüksek ve kritik • " + open, 6), (_plans, "Yaklaşan bakımlar", "Gecikenler ve 30 gün • " + open, 6));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Kod ile kurulan mutlak satır yükseklikleri ekran ölçeğine göre büyütülür.
        var scale = DeviceDpi / 96f;
        if (scale <= 1 || _layout.Tag is not null) return;
        _layout.Tag = scale;
        foreach (RowStyle style in _layout.RowStyles) style.Height *= scale;
        _layout.Height = (int)(_layout.Height * scale);
        _calendar.Height = (int)(_calendar.Height * scale);
    }

    protected override async Task LoadAsync()
    {
        if (_from.DateTime.Date > _to.DateTime.Date) throw new Domain.Common.DomainValidationException("Başlangıç tarihi bitiş tarihinden sonra olamaz.");
        // Bağlantı yoksa burada tek hata gösterilir; kartların her biri ayrı pencere açmaz.
        var tree = await _presenter.EquipmentAsync();
        if (IsDisposed) return;
        UiEditors.Fill(_equipment, tree.Select(x => new Option<int>(x.Id, $"{x.Code} • {x.Name}")).Prepend(new Option<int>(0, "Tüm tesis")));
        var root = _equipment.Id() is var id && id > 0 ? id : (int?)null;
        var names = tree.ToDictionary(x => x.Id, x => x.Name);
        bool InScope(int equipment) => root is not int top || !EquipmentHierarchy.IsAllowedParent(tree, top, equipment);
        var failed = 0;
        async Task<T?> Read<T>(Func<Task<T>> read, params Control[] contents) where T : class
        {
            try { return await read(); }
            catch (Exception exception)
            {
                UiErrors.Log(exception);
                failed++;
                if (!IsDisposed) foreach (var content in contents) _cards[content].SetMessage("Bu bölüm yüklenemedi.\nYenile (F5) ile tekrar deneyin.");
                return null;
            }
        }
        var agenda = _day.Parent!;
        var orders = (await Read(_presenter.OrdersAsync, _orders, agenda))?.Where(x => InScope(x.EquipmentId)).ToArray();
        var plans = (await Read(_presenter.PlansAsync, _plans, agenda))?.Where(x => InScope(x.EquipmentId)).ToArray();
        var failures = (await Read(_presenter.FailuresAsync, _failures))?.Where(x => InScope(x.EquipmentId) && x.Status is (FailureStatus.Open or FailureStatus.InReview)).ToArray();
        var kpi = _presenter.SeesPlant
            ? await Read(() => _presenter.KpiAsync(root, _from.DateTime.Date, _to.DateTime.Date), _trend, _mix, _availability, _compliance, _pareto, _cost) : null;
        var stock = _presenter.SeesStock ? await Read(_presenter.StockAlertsAsync, _stock) : null;
        var advice = _presenter.SeesAdvisor ? await Read(_presenter.AdviceAsync, _advice) : null;
        if (IsDisposed) return;
        var open = orders?.Where(x => x.Status is not (WorkOrderStatus.Closed or WorkOrderStatus.Cancelled) && (!_presenter.OnlyOwn || x.Status != WorkOrderStatus.Completed)).ToArray();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var upcoming = plans?.Where(x => x.IsActive && (x.IsDue(today) || x.PeriodUnit != MaintenancePeriodUnit.WorkingHour && x.NextDueDate <= today.AddDays(30)))
            .OrderByDescending(x => x.IsDue(today)).ThenBy(x => x.NextDueDate).ToArray();
        ShowMetrics(orders, open, failures, upcoming, kpi, today);
        if (open is not null)
        {
            Show(_orders, open.OrderByDescending(x => x.Priority).ThenBy(x => x.PlannedStartAt ?? DateTimeOffset.MaxValue).Select(x => new WorkOrderRow(x)).ToArray(),
                _presenter.OnlyOwn ? "Size atanmış açık iş yok." : "Açık iş emri yok.", "Id", view =>
                {
                    foreach (var field in new[] { nameof(WorkOrderRow.Kind), nameof(WorkOrderRow.PlannedEnd), nameof(WorkOrderRow.Created), nameof(WorkOrderRow.Description) }) view.Columns[field].Visible = false;
                    foreach (var (field, width) in new[] { (nameof(WorkOrderRow.Priority), 125), (nameof(WorkOrderRow.Number), 150), (nameof(WorkOrderRow.Equipment), 190), (nameof(WorkOrderRow.Status), 160), (nameof(WorkOrderRow.Technician), 120), (nameof(WorkOrderRow.PlannedStart), 105) }) view.Columns[field].Width = width;
                    view.Columns[nameof(WorkOrderRow.PlannedStart)].Caption = "Planlanan";
                    view.Columns[nameof(WorkOrderRow.PlannedStart)].DisplayFormat.FormatString = "dd.MM HH:mm";
                    if (_presenter.OnlyOwn) view.Columns[nameof(WorkOrderRow.Technician)].Visible = false;
                });
            if (_presenter.SeesPlant) ShowStatus(open);
        }
        if (failures is not null)
            Show(_failures, failures.Where(x => x.Severity >= FailureSeverity.High).OrderByDescending(x => x.Severity).ThenBy(x => x.ReportedAt).Select(x => new FailureLine(x)).ToArray(), "Açık yüksek veya kritik arıza yok.", firstTime: view =>
            {
                foreach (var (field, width) in new[] { (nameof(FailureLine.Severity), 105), (nameof(FailureLine.Equipment), 180), (nameof(FailureLine.Description), 230), (nameof(FailureLine.At), 100) }) view.Columns[field].Width = width;
                view.Columns[nameof(FailureLine.At)].DisplayFormat.FormatString = "dd.MM HH:mm";
            });
        if (upcoming is not null)
            Show(_plans, upcoming.Select(x => new PlanLine(x, names.GetValueOrDefault(x.EquipmentId, "Ekipman"), x.IsDue(today))).ToArray(), "30 gün içinde bakım vadesi yok.", firstTime: view => { foreach (var (field, width) in new[] { (nameof(PlanLine.Due), 145), (nameof(PlanLine.Equipment), 190), (nameof(PlanLine.Name), 230) }) view.Columns[field].Width = width; });
        if (stock is not null) Show(_stock, stock.Select(x => new StockLine(x)).ToArray(), "Bütün parçalar minimum stoğun üzerinde.", firstTime: view => { foreach (var (field, width) in new[] { (nameof(StockLine.Part), 280), (nameof(StockLine.Stock), 90), (nameof(StockLine.Minimum), 90) }) view.Columns[field].Width = width; });
        if (advice is not null) Show(_advice, advice.Select(x => new AdviceLine(x)).ToArray(), "Karar bekleyen öneri yok.", nameof(AdviceLine.Title), view => { foreach (var (field, width) in new[] { (nameof(AdviceLine.Severity), 105), (nameof(AdviceLine.Title), 330), (nameof(AdviceLine.Suggestion), 230) }) view.Columns[field].Width = width; });
        if (kpi is not null) ShowCharts(kpi);
        if (orders is not null && plans is not null)
        {
            _cards[agenda].SetMessage(null);
            _days = CalendarItem.Build(orders, plans, names, false, false).ToLookup(x => x.Start.Date);
            _calendar.Refresh();
            ShowDay();
        }
        Status.Text = failed == 0 ? $"Güncellendi {DateTime.Now:HH:mm}" : $"{failed} bölüm yüklenemedi • {DateTime.Now:HH:mm}";
    }

    private void Show<T>(ListGrid grid, IReadOnlyList<T> rows, string empty, string? key = "Id", Action<DevExpress.XtraGrid.Views.Grid.GridView>? firstTime = null) where T : class
    {
        _cards[grid].SetMessage(rows.Count == 0 ? empty : null);
        grid.Bind(rows, key, firstTime);
    }

    private void ShowMetrics(IReadOnlyList<WorkOrderListItemDto>? orders, IReadOnlyList<WorkOrderListItemDto>? open, IReadOnlyList<FailureListItemDto>? failures,
        IReadOnlyList<MaintenancePlan>? upcoming, KpiDashboard? kpi, DateOnly today)
    {
        const string none = "—";
        if (_presenter.OnlyOwn)
        {
            if (orders is null) { Metrics.Set(); return; }
            var own = OwnWorkSummary.Calculate(orders, new DateTimeOffset(DateTime.Today.AddDays(-30)), DateTimeOffset.Now);
            Metrics.Set(new("AÇIK İŞİM", own.Open.ToString(), "Size atanan açık iş emirleri", UiColors.Teal),
                new("DEVAM EDEN", own.InProgress.ToString(), "Şu anda çalıştığınız", UiColors.Teal),
                new("PARÇA BEKLEYEN", own.WaitingForParts.ToString(), "Stok girişi bekliyor", UiColors.Amber),
                new("PLANI GEÇEN", own.Overdue.ToString(), "Planlanan bitişi geçmiş", UiColors.Red),
                new("TAMAMLANAN", own.CompletedInPeriod.ToString(), "Son 30 gün", UiColors.Teal),
                new("İŞÇİLİK", $"{own.LaborHoursInPeriod:0.#} sa", "Son 30 gün", UiColors.Teal));
            return;
        }
        var summary = kpi?.Summary;
        Metrics.Set(new("AÇIK İŞ EMRİ", open?.Count.ToString() ?? none, $"{open?.Count(x => x.Status == WorkOrderStatus.Created) ?? 0} atama bekliyor", UiColors.Teal),
            new("KRİTİK ARIZA", failures?.Count(x => x.Severity == FailureSeverity.Critical).ToString() ?? none, $"Toplam {failures?.Count ?? 0} açık arıza", UiColors.Red),
            new("VADESİ GELEN", upcoming?.Count(x => x.IsDue(today)).ToString() ?? none, $"30 günde {upcoming?.Count(x => !x.IsDue(today)) ?? 0} bakım daha", UiColors.Amber),
            new("MTTR", summary is null ? none : summary.MttrHours is { } mttr ? $"{mttr:0.#} sa" : "Veri yok", "Ortalama onarım süresi", UiColors.Teal),
            new("MTBF", summary is null ? none : summary.IsFailureFree ? "Arızasız" : summary.MtbfHours is { } mtbf ? $"{mtbf:N0} sa" : "Veri yok", "Arızalar arası süre", UiColors.Teal),
            new("BAKIM MALİYETİ", summary is null ? none : $"{summary.TotalCost:N0}", $"{summary?.Currency} • seçili dönem", UiColors.Amber));
    }

    private void ShowCharts(KpiDashboard data)
    {
        static string Month(int year, int month) => new DateTime(year, month, 1).ToString("MMM yy", Turkish);
        foreach (var chart in new Control[] { _trend, _mix, _availability, _compliance, _pareto, _cost }) _cards[chart].SetMessage(null);
        if (data.MonthlyFailureTrend.All(x => x.FailureCount == 0)) _cards[_trend].SetMessage("Seçili dönemde arıza yok.");
        UiCharts.Lines(_trend, "0.#",
            new("Arıza", UiColors.Series1, data.MonthlyFailureTrend.Select(x => (Month(x.Year, x.Month), (double)x.FailureCount)).ToArray()),
            new("3 aylık ortalama", UiColors.Series2, data.MonthlyFailureTrend.Select(x => (Month(x.Year, x.Month), (double)x.MovingAverage3)).ToArray()));
        var months = data.MonthlyMaintenance;
        if (months.All(x => x.PreventiveCount + x.CorrectiveCount == 0)) foreach (var chart in new[] { _mix, _cost }) _cards[chart].SetMessage("Seçili dönemde kapatılan iş emri yok.");
        UiCharts.Bars(_mix, true, false, false, "0",
            new("Planlı", UiColors.Series1, months.Select(x => (Month(x.Year, x.Month), (double)x.PreventiveCount)).ToArray()),
            new("Düzeltici", UiColors.Series2, months.Select(x => (Month(x.Year, x.Month), (double)x.CorrectiveCount)).ToArray()));
        UiCharts.Bars(_cost, true, false, false, "N0",
            new("Parça", UiColors.Series1, months.Select(x => (Month(x.Year, x.Month), (double)x.PartsCost)).ToArray()),
            new("İşçilik", UiColors.Series2, months.Select(x => (Month(x.Year, x.Month), (double)x.LaborCost)).ToArray()));
        UiCharts.Gauge(_availability, data.Summary.AvailabilityPercent, UiColors.Series1);
        UiCharts.Gauge(_compliance, data.Summary.PmCompliancePercent, UiColors.Series3);
        var causes = data.FailurePareto.Take(6).ToArray();
        if (causes.Length == 0) _cards[_pareto].SetMessage("Seçili dönemde arıza yok.");
        UiCharts.Bars(_pareto, false, true, true, "0", new UiCharts.SeriesData("Arıza", UiColors.Series1,
            causes.Select(x => ($"{x.CauseName} (%{x.SharePercent:0})", (double)x.FailureCount)).ToArray()));
    }

    private void ShowStatus(IReadOnlyList<WorkOrderListItemDto> open)
    {
        _cards[_status].SetMessage(open.Count == 0 ? "Açık iş emri yok." : null);
        UiCharts.Bars(_status, false, true, true, "0", new UiCharts.SeriesData("İş emri", UiColors.Series3,
            new[] { WorkOrderStatus.Created, WorkOrderStatus.Assigned, WorkOrderStatus.InProgress, WorkOrderStatus.WaitingForParts, WorkOrderStatus.Completed }
                .Select(x => (UiLabels.WorkOrder(x), (double)open.Count(order => order.Status == x))).ToArray()));
    }

    private void ShowDay() => _day.Bind(_days[_calendar.DateTime.Date].OrderBy(x => x.AllDay).ThenBy(x => x.Start).Select(x => new DayLine(x)).ToArray(), null);

    private sealed class DayLine(CalendarItem item)
    {
        [Browsable(false)] public CalendarItem Item => item;
        [DisplayName("Seçili gün")] public string Text => (item.AllDay ? "" : $"{item.Start:HH:mm} ") + item.Subject;
    }

    private sealed class FailureLine(FailureListItemDto item)
    {
        [Browsable(false)] public FailureListItemDto Item => item;
        [Browsable(false)] public int Id => item.Id;
        [DisplayName("Ciddiyet")] public string Severity => UiLabels.Severity(item.Severity);
        [DisplayName("Ekipman")] public string Equipment => item.EquipmentName;
        [DisplayName("Açıklama")] public string Description => item.Description;
        [DisplayName("Bildirim")] public DateTime At => item.ReportedAt.LocalDateTime;
    }

    private sealed class PlanLine(MaintenancePlan plan, string equipment, bool due)
    {
        [Browsable(false)] public MaintenancePlan Plan => plan;
        [Browsable(false)] public int Id => plan.Id;
        [Browsable(false)] public bool IsDue => due;
        [DisplayName("Vade")] public string Due => plan.PeriodUnit == MaintenancePeriodUnit.WorkingHour ? "Saat doldu" : $"{plan.NextDueDate:dd.MM.yyyy}{(due ? " • geldi" : "")}";
        [DisplayName("Ekipman")] public string Equipment => equipment;
        [DisplayName("Plan")] public string Name => plan.Name;
    }

    private sealed class StockLine(SparePart part)
    {
        [Browsable(false)] public int Id => part.Id;
        [DisplayName("Parça")] public string Part => part.Name;
        [DisplayName("Stok")] public decimal Stock => part.StockQuantity;
        [DisplayName("Minimum")] public decimal Minimum => part.MinimumStock;
    }

    private sealed class AdviceLine(TrackedRecommendation item)
    {
        [Browsable(false)] public TrackedRecommendation Item => item;
        [DisplayName("Önem")] public string Severity => AdvisorRow.Label(item.Recommendation.Severity);
        [DisplayName("Öneri")] public string Title => item.Recommendation.Title;
        [DisplayName("Önerilen eylem")] public string Suggestion => item.Recommendation.SuggestedAction;
    }
}
