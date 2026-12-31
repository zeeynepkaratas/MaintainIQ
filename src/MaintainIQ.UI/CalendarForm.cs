using DevExpress.XtraEditors;
using DevExpress.XtraScheduler;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Domain.ValueObjects;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Security;

namespace MaintainIQ.UI;

/// <summary>Takvimde gösterilen iş emri veya plan vadesi. Scheduler eşlemesi için yazılabilir özellikler taşır.</summary>
internal sealed class CalendarItem
{
    public const int Unassigned = 0;
    public const int Plans = -1;
    public string Id { get; set; } = "";
    public int RecordId { get; set; }
    public bool IsPlan { get; set; }
    public bool CanMove { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public bool AllDay { get; set; }
    public string Subject { get; set; } = "";
    public string Description { get; set; } = "";
    public int ResourceId { get; set; }
    public Priority Priority { get; set; }

    /// <summary>Planlanmamış iş emri vade veya oluşturma gününde tüm gün olarak görünür. Saatlik planların takvim vadesi yoktur.</summary>
    public static IReadOnlyList<CalendarItem> Build(
        IEnumerable<WorkOrderListItemDto> orders, IEnumerable<MaintenancePlan> plans, IReadOnlyDictionary<int, string> equipment, bool canAssign, bool canPlan) =>
        orders.Where(x => x.Status != WorkOrderStatus.Cancelled).Select(x =>
        {
            var planned = x.PlannedStartAt is not null && x.PlannedEndAt is not null;
            var day = (x.DueDate ?? x.CreatedAt.LocalDateTime).Date;
            return new CalendarItem
            {
                Id = "W" + x.Id, RecordId = x.Id, CanMove = canAssign && x.Status is (WorkOrderStatus.Created or WorkOrderStatus.Assigned),
                Start = planned ? x.PlannedStartAt!.Value.LocalDateTime : day, End = planned ? x.PlannedEndAt!.Value.LocalDateTime : day.AddDays(1),
                AllDay = !planned, Subject = $"{x.EquipmentName} • {UiLabels.WorkOrder(x.Status)}", Description = $"{x.Number}\n{x.Description}",
                ResourceId = x.AssignedTechnicianId ?? Unassigned, Priority = x.Priority
            };
        }).Concat(plans.Where(x => x.IsActive && x.PeriodUnit != MaintenancePeriodUnit.WorkingHour).Select(x => new CalendarItem
        {
            Id = "P" + x.Id, RecordId = x.Id, IsPlan = true, CanMove = canPlan, AllDay = true,
            Start = x.NextDueDate.ToDateTime(TimeOnly.MinValue), End = x.NextDueDate.AddDays(1).ToDateTime(TimeOnly.MinValue),
            Subject = $"{x.Name} • {equipment.GetValueOrDefault(x.EquipmentId, "Ekipman")}", Description = "Bakım planı vadesi", ResourceId = Plans, Priority = x.Priority
        })).ToArray();
}

internal sealed record CalendarResource(int Id, string Name);

internal sealed class CalendarForm : ModuleForm
{
    private readonly WorkOrderPresenter _orders;
    private readonly PlanPresenter _plans;
    private readonly Navigator _navigator;
    private readonly ICurrentUser _user;
    private readonly SchedulerControl _scheduler = new() { Dock = DockStyle.Fill };
    private readonly SchedulerDataStorage _storage = new();
    private readonly ComboBoxEdit _view = UiEditors.Combo(
        [new Option<SchedulerViewType>(SchedulerViewType.Timeline, "Zaman çizelgesi"), new Option<SchedulerViewType>(SchedulerViewType.Day, "Gün"),
         new Option<SchedulerViewType>(SchedulerViewType.WorkWeek, "Çalışma haftası"), new Option<SchedulerViewType>(SchedulerViewType.Month, "Ay")]);
    private IReadOnlyList<CalendarItem> _items = [];
    private Dictionary<int, MaintenancePlan> _planById = [];

    public CalendarForm(WorkOrderPresenter orders, PlanPresenter plans, Navigator navigator, ICurrentUser user)
    {
        (_orders, _plans, _navigator, _user) = (orders, plans, navigator, user);
        Text = "Bakım takvimi";
        Heading.Title = "Bakım takvimi";
        Heading.Subtitle = orders.CanAssign
            ? "İşi teknisyenin satırına sürükleyerek atayın; planı sürükleyerek vadesini değiştirin. Çift tıklama kaydı açar."
            : "Planlanan işler ve bakım vadeleri. Çift tıklama iş emrini açar.";
        ConfigureScheduler();
        var navigatorPanel = new Panel { Dock = DockStyle.Left, Width = 262, BackColor = Color.White, Padding = new Padding(12) };
        navigatorPanel.Controls.Add(new DateNavigator { Dock = DockStyle.Fill, ShowTodayButton = false, SchedulerControl = _scheduler });
        HandleCreated += (_, _) => navigatorPanel.Width = 300 * DeviceDpi / 96;
        Controls.Add(_scheduler);
        Controls.Add(navigatorPanel);
        var filters = new FilterBar().Field("Görünüm", _view, 170);
        Controls.Add(filters);
        Controls.SetChildIndex(filters, Controls.GetChildIndex(Toolbar));
        navigatorPanel.BringToFront();
        _scheduler.BringToFront();
        _view.SelectedIndexChanged += (_, _) => _scheduler.ActiveViewType = _view.Value<SchedulerViewType>();
        Action("Yenile (F5)", ReloadAsync);
        Action("Bugün", () => { _scheduler.Start = DateTime.Today; return Task.CompletedTask; }, icon: "calendar");
        Action("Plan ekle", AddPlanAsync, plans.CanManage, "add", true);
        Action("İş emirleri", () => { navigator.Open<WorkOrderForm>(); return Task.CompletedTask; }, icon: "workorder");
    }

    private void ConfigureScheduler()
    {
        var map = _storage.Appointments.Mappings;
        map.AppointmentId = nameof(CalendarItem.Id);
        map.Start = nameof(CalendarItem.Start);
        map.End = nameof(CalendarItem.End);
        map.AllDay = nameof(CalendarItem.AllDay);
        map.Subject = nameof(CalendarItem.Subject);
        map.Description = nameof(CalendarItem.Description);
        map.ResourceId = nameof(CalendarItem.ResourceId);
        _storage.Resources.Mappings.Id = nameof(CalendarResource.Id);
        _storage.Resources.Mappings.Caption = nameof(CalendarResource.Name);
        _scheduler.DataStorage = _storage;
        _scheduler.GroupType = SchedulerGroupType.Resource;
        _scheduler.ActiveViewType = SchedulerViewType.Timeline;
        _scheduler.Start = DateTime.Today;
        _scheduler.OptionsView.FirstDayOfWeek = FirstDayOfWeek.Monday;
        Metrics.Visible = false;
        _scheduler.OptionsView.ResourceHeaders.RotateCaption = false;
        _scheduler.OptionsView.ResourceHeaders.Height = 130;
        _scheduler.TimelineView.GetBaseTimeScale().Width = 118;
        _scheduler.TimelineView.ResourcesPerPage = 6;
        _scheduler.TimelineView.AppointmentDisplayOptions.StartTimeVisibility = AppointmentTimeVisibility.Never;
        _scheduler.TimelineView.AppointmentDisplayOptions.EndTimeVisibility = AppointmentTimeVisibility.Never;
        _scheduler.DayView.ResourcesPerPage = 4;
        _scheduler.WorkWeekView.ResourcesPerPage = 2;
        _scheduler.MonthView.ResourcesPerPage = 1;
        _scheduler.MonthView.WeekCount = 5;
        _scheduler.DayView.TopRowTime = _scheduler.WorkWeekView.TopRowTime = TimeSpan.FromHours(8);
        var custom = _scheduler.OptionsCustomization;
        custom.AllowAppointmentCreate = custom.AllowAppointmentDelete = custom.AllowAppointmentCopy = custom.AllowInplaceEditor = UsedAppointmentType.None;
        custom.AllowAppointmentDrag = custom.AllowAppointmentDragBetweenResources = custom.AllowAppointmentResize = UsedAppointmentType.Custom;
        _scheduler.AllowAppointmentDrag += (_, e) => e.Allow = Find(e.Appointment)?.CanMove == true;
        _scheduler.AllowAppointmentDragBetweenResources += (_, e) => e.Allow = Find(e.Appointment) is { CanMove: true, IsPlan: false };
        _scheduler.AllowAppointmentResize += (_, e) => e.Allow = Find(e.Appointment) is { CanMove: true, IsPlan: false, AllDay: false };
        _scheduler.PopupMenuShowing += (_, e) => e.Menu.Items.Clear();
        _scheduler.EditAppointmentFormShowing += (_, e) =>
        {
            e.Handled = true;
            if (Find(e.Appointment) is not { } item) return;
            if (item.IsPlan) _navigator.Open<MaintenancePlanForm>(item.RecordId); else _navigator.Open<WorkOrderForm>(item.RecordId);
        };
        // Takvim kendi başına değiştirmez: servis kabul ederse yenilenen veriyle taşınır.
        _scheduler.AppointmentDrop += (_, e) => { e.AllowAll = false; Change(e.SourceAppointment, e.EditedAppointment); };
        _scheduler.AppointmentResized += (_, e) => { e.Allow = false; e.Handled = true; Change(e.SourceAppointment, e.EditedAppointment); };
        _scheduler.AppointmentViewInfoCustomizing += (_, e) =>
        {
            if (Find(e.ViewInfo.Appointment) is not { } item) return;
            var color = UiColors.Of(item.Priority);
            e.ViewInfo.Appearance.BackColor = ControlPaint.LightLight(color);
            e.ViewInfo.Appearance.BorderColor = color;
            e.ViewInfo.Appearance.ForeColor = UiColors.Ink;
        };
    }

    private CalendarItem? Find(Appointment appointment) => _items.FirstOrDefault(x => x.Id.Equals(appointment.Id));

    private void Change(Appointment source, Appointment edited)
    {
        if (Find(source) is not { CanMove: true } item) return;
        var (start, end, resource) = (edited.Start, edited.End, edited.ResourceId is int id ? id : item.ResourceId);
        BeginInvoke(async () => await ExecuteAsync(() => ApplyAsync(item, start, end, resource)));
    }

    internal async Task ApplyAsync(CalendarItem item, DateTime start, DateTime end, int resource)
    {
        if (item.IsPlan)
        {
            var plan = _planById[item.RecordId];
            var due = DateOnly.FromDateTime(start);
            if (due == plan.NextDueDate || !Confirm($"“{plan.Name}” planının vadesi {due:dd.MM.yyyy} olsun mu?", "Bakım vadesi")) return;
            await SaveAsync(() => _plans.UpdateAsync(new(plan.Id, plan.Name, plan.PeriodValue, plan.PeriodUnit, plan.Priority, plan.EstimatedDurationMinutes, due)), "Bakım vadesi değişti", plan.Name);
            return;
        }
        if (resource <= 0) throw new Domain.Common.DomainValidationException("İş emrini bir teknisyenin satırına bırakın.");
        // Tüm gün görünen planlanmamış iş, bırakıldığı günde mesai başlangıcına iki saat olarak yerleşir.
        if (item.AllDay) { start = start.Date.AddHours(8); end = start.AddHours(2); }
        var window = new DateRange(new DateTimeOffset(start), new DateTimeOffset(end));
        await SaveAsync(() => WorkOrderForm.AssignWithApprovalAsync(this, _orders, item.RecordId, resource, window), "İş emri planlandı", $"{item.Subject} • {start:dd.MM.yyyy HH:mm}");
    }

    private async Task AddPlanAsync()
    {
        using var dialog = new PlanEditor(null, await _plans.EquipmentAsync());
        if (dialog.ShowDialog(this) == DialogResult.OK) await SaveAsync(() => _plans.CreateAsync(dialog.Create()), "Bakım planı eklendi", dialog.PlanName);
    }

    protected override async Task LoadAsync()
    {
        var orders = await _orders.LoadAsync(false);
        var plans = await _plans.LoadAsync();
        var equipment = (await _plans.EquipmentAsync()).ToDictionary(x => x.Id, x => x.Name);
        List<CalendarResource> resources = [];
        if (_orders.CanAssign)
            resources.AddRange((await _orders.TechniciansAsync()).Where(x => x.IsActive || orders.Any(o => o.AssignedTechnicianId == x.Id)).Select(x => new CalendarResource(x.Id, x.FullName)));
        else
            resources.AddRange(orders.Where(x => x.AssignedTechnicianId is not null).GroupBy(x => x.AssignedTechnicianId!.Value).Select(x => new CalendarResource(x.Key, x.First().TechnicianName ?? "Teknisyen")));
        if (IsDisposed) return;
        if (_orders.OnlyOwn && resources.Count == 0) resources.Add(new(_user.PersonId, "İşlerim"));
        if (!_orders.OnlyOwn) resources.Add(new(CalendarItem.Unassigned, "Atanmamış"));
        resources.Add(new(CalendarItem.Plans, "Bakım planları"));
        _planById = plans.ToDictionary(x => x.Id);
        _items = CalendarItem.Build(orders, plans, equipment, _orders.CanAssign, _plans.CanManage);
        _scheduler.BeginUpdate();
        try
        {
            _storage.Resources.DataSource = resources;
            _storage.Appointments.DataSource = _items.ToList();
        }
        finally { _scheduler.EndUpdate(); }
        var today = DateTime.Today;
        var week = today.AddDays(7);
        Status.Text = string.Join(" • ",
            $"Bugün {_items.Count(x => !x.IsPlan && !x.AllDay && x.Start < today.AddDays(1) && x.End > today)} iş",
            $"7 gün içinde {_items.Count(x => x.IsPlan && x.Start >= today && x.Start < week)} bakım vadesi",
            $"{_items.Count(x => x.IsPlan && x.Start < today)} geciken plan",
            $"{orders.Count(x => x.PlannedStartAt is null && x.Status == WorkOrderStatus.Created)} planlanmamış iş",
            "Renk önceliği gösterir; başlamış işler taşınamaz.");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _storage.Dispose();
    }
}
