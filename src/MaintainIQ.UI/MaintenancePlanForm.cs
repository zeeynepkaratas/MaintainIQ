using DevExpress.XtraEditors;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Security;

namespace MaintainIQ.UI;

internal sealed class PlanPresenter(IMaintenancePlanService plans, IEquipmentService equipment, IPermissionService permissions)
{
    public bool CanManage => permissions.HasPermission(Permission.ManageMaintenancePlan);
    public Task<IReadOnlyList<MaintenancePlan>> LoadAsync() => plans.GetAllAsync();
    public Task<IReadOnlyList<EquipmentTreeItemDto>> EquipmentAsync() => equipment.GetTreeAsync();
    public Task CreateAsync(CreateMaintenancePlanCommand command) => plans.CreateAsync(command);
    public Task UpdateAsync(UpdateMaintenancePlanCommand command) => plans.UpdateAsync(command);
    public Task SetActiveAsync(int id, bool active) => active ? plans.ActivateAsync(id) : plans.DeactivateAsync(id);
    public Task RecordHoursAsync(int id, decimal hours) => plans.RecordOperatingHoursAsync(id, hours);
}

internal sealed class MaintenancePlanForm : ModuleForm, IRecordModule
{
    private readonly PlanPresenter _presenter;
    private readonly MainPresenter _engine;
    private readonly ListGrid _grid;
    private IReadOnlyList<EquipmentTreeItemDto> _equipment = [];
    private int? _pending;

    public MaintenancePlanForm(PlanPresenter presenter, MainPresenter engine, ICurrentUser user)
    {
        _presenter = presenter;
        _engine = engine;
        Text = "Bakım planları";
        Heading.Title = "Planlı bakım";
        Heading.Subtitle = "Takvime veya çalışma saatine bağlı planlar; vadesi gelen planlardan otomatik iş emri.";
        _grid = new ListGrid(GridLayoutFile.PathFor(user.UserAccountId, "maintenance-plans"))
            .Mark<PlanGridRow>(nameof(PlanGridRow.State), x => x.Plan.IsActive ? UiColors.Series1 : UiColors.Muted)
            .Mark<PlanGridRow>(nameof(PlanGridRow.Due), x => x.IsDue ? UiColors.Red : null)
            .Mark<PlanGridRow>(nameof(PlanGridRow.Priority), x => UiColors.Of(x.Plan.Priority));
        Controls.Add(_grid);
        _grid.BringToFront();
        Action("Yenile (F5)", ReloadAsync);
        Action("Yeni plan", () => EditAsync(null), presenter.CanManage, "add", true);
        Action("Düzenle", () => EditAsync(Selected()), presenter.CanManage);
        Action("Aktif / pasif", ToggleAsync, presenter.CanManage, "plan");
        Action("Çalışma saati gir", HoursAsync, presenter.CanManage, "edit");
        Action("Bakım motorunu çalıştır", RunEngineAsync, presenter.CanManage, "play");
        ListActions(_grid, "BakimPlanlari");
        NewRecord = presenter.CanManage ? () => EditAsync(null) : null;
    }

    private MaintenancePlan Selected() => _grid.Current<PlanGridRow>()?.Plan ?? throw new DomainValidationException("Önce bir bakım planı seçin.");

    public async Task ShowRecordAsync(int id)
    {
        _pending = id;
        if (_grid.DataSource is not null) await ExecuteAsync(ReloadAsync);
    }

    protected override async Task LoadAsync()
    {
        var plans = await _presenter.LoadAsync();
        var equipment = await _presenter.EquipmentAsync();
        if (IsDisposed) return;
        _equipment = equipment;
        var names = equipment.ToDictionary(x => x.Id, x => x.Name);
        _grid.Bind(plans.Select(p => new PlanGridRow(p, names.GetValueOrDefault(p.EquipmentId, "Ekipman"))).ToArray(), firstTime: PlanGridRow.Columns);
        if (_pending is int id) { _pending = null; _grid.Select<PlanGridRow>(x => x.Id == id); }
        var today = DateOnly.FromDateTime(DateTime.Today);
        Metrics.Set(new("AKTİF PLANLAR", plans.Count(p => p.IsActive).ToString(), "Planlı bakım programınız", UiColors.Teal),
            new("VADESİ GELEN", plans.Count(p => p.IsDue(today)).ToString(), "Bakımı bekleyen planlar", UiColors.Amber),
            new("30 GÜN İÇİNDE", plans.Count(p => p.IsActive && p.PeriodUnit != MaintenancePeriodUnit.WorkingHour && p.NextDueDate > today && p.NextDueDate <= today.AddDays(30)).ToString(), "Yaklaşan takvim bakımları", UiColors.Teal),
            new("SAATLİK TAKİP", plans.Count(p => p.IsActive && p.PeriodUnit == MaintenancePeriodUnit.WorkingHour).ToString(), "Çalışma saati bazlı bakım", UiColors.Teal));
        ShowEmpty(plans.Count == 0, "Planlı bakım burada başlıyor", _presenter.CanManage ? "“Yeni plan” ile bir ekipmana periyodik bakım tanımlayın." : "Henüz tanımlanmış bakım planı yok.");
        Status.Text = $"{plans.Count} bakım planı";
    }

    private async Task EditAsync(MaintenancePlan? plan)
    {
        using var dialog = new PlanEditor(plan, _equipment);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await SaveAsync(() => plan is null ? _presenter.CreateAsync(dialog.Create()) : _presenter.UpdateAsync(dialog.Update(plan.Id)),
            plan is null ? "Bakım planı eklendi" : "Bakım planı güncellendi", dialog.PlanName);
    }

    private async Task ToggleAsync()
    {
        var plan = Selected();
        if (Confirm($"“{plan.Name}” planı {(plan.IsActive ? "pasifleştirilsin" : "yeniden etkinleştirilsin")} mi?", "Bakım planı"))
            await SaveAsync(() => _presenter.SetActiveAsync(plan.Id, !plan.IsActive), "Plan durumu güncellendi", plan.Name);
    }

    private async Task HoursAsync()
    {
        var plan = Selected();
        if (plan.PeriodUnit != MaintenancePeriodUnit.WorkingHour) throw new DomainValidationException("Bu plan takvime bağlı; çalışma saati girilmez.");
        using var dialog = new NumberDialog($"{plan.Name} • Çalışma saati", "Güncel sayaç (saat) *", plan.RecordedOperatingHours, plan.RecordedOperatingHours, 10_000_000, 1);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await SaveAsync(() => _presenter.RecordHoursAsync(plan.Id, dialog.Value), "Çalışma saati kaydedildi", plan.Name);
    }

    private async Task RunEngineAsync()
    {
        PlanGenerationResult? result = null;
        await WithOverlayAsync(async () => result = await _engine.RunEngineAsync(CancellationToken.None));
        await ReloadAsync();
        if (result is null) { Status.Text = "Bakım motoru zaten çalışıyor."; return; }
        if (EngineNotice.Create(result, true) is { } notice) Notify(notice.Title, notice.Text);
    }
}

internal sealed class PlanEditor : EditDialog
{
    private readonly LookUpEdit _equipment;
    private readonly TextEdit _name = new();
    private readonly SpinEdit _period;
    private readonly ComboBoxEdit _unit;
    private readonly ComboBoxEdit _priority;
    private readonly SpinEdit _duration;
    private readonly DateEdit _due;
    private readonly SpinEdit _hours;
    private readonly SpinEdit _nextHours;
    public string PlanName => _name.Text.Trim();
    private bool ByHour => _unit.Value<MaintenancePeriodUnit>() == MaintenancePeriodUnit.WorkingHour;

    public PlanEditor(MaintenancePlan? plan, IEnumerable<EquipmentTreeItemDto> equipment) : base(plan is null ? "Yeni bakım planı" : "Bakım planını düzenle")
    {
        ClientSize = new Size(640, 540);
        _equipment = UiEditors.Lookup(equipment.Where(x => x.Status != EquipmentStatus.Retired || x.Id == plan?.EquipmentId)
            .Select(x => new Option<int>(x.Id, $"{x.Code} • {x.Name}")), plan?.EquipmentId ?? 0, "Ekipman seçin");
        _equipment.Enabled = plan is null;
        _name.Text = plan?.Name ?? "";
        _period = UiEditors.Number(plan?.PeriodValue ?? 1, 1, 100_000);
        _unit = UiEditors.Combo(Enum.GetValues<MaintenancePeriodUnit>()
            .Where(x => plan is null || (x == MaintenancePeriodUnit.WorkingHour) == (plan.PeriodUnit == MaintenancePeriodUnit.WorkingHour))
            .Select(x => new Option<MaintenancePeriodUnit>(x, UiLabels.Period(x))));
        _unit.Choose(plan?.PeriodUnit ?? MaintenancePeriodUnit.Month);
        _priority = UiEditors.Combo(UiEditors.Priorities());
        _priority.Choose(plan?.Priority ?? Priority.Normal);
        _duration = UiEditors.Number(plan?.EstimatedDurationMinutes ?? 60, 1, 100_000);
        _due = FilterBar.Date(plan?.NextDueDate.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today.AddMonths(1));
        _hours = UiEditors.Number(0, 0, 10_000_000, 1);
        _nextHours = UiEditors.Number(0, 0, 10_000_000, 1);
        Field("Ekipman *", _equipment);
        Field("Plan adı *", _name);
        Field("Periyot *", _period);
        Field("Birim *", _unit);
        Field("Öncelik *", _priority);
        Field("Tahmini süre (dk) *", _duration);
        Field(plan is null ? "İlk vade *" : "Sonraki vade *", _due);
        if (plan is null)
        {
            Field("Güncel sayaç (saat)", _hours);
            Field("İlk bakım sayacı (saat)", _nextHours);
        }
        void Toggle()
        {
            _due.Enabled = !ByHour;
            _hours.Enabled = _nextHours.Enabled = ByHour;
        }
        _unit.SelectedIndexChanged += (_, _) => Toggle();
        Toggle();
        Rule(_equipment, FieldRule.Selected("Ekipman seçin."));
        Rule(_name, FieldRule.Text("Plan adı zorunludur.", 160));
        Rule(_nextHours, new FieldRule(_ => ByHour && plan is null && _nextHours.Value <= _hours.Value ? "İlk bakım sayacı güncel sayaçtan büyük olmalıdır." : null));
    }

    public CreateMaintenancePlanCommand Create() => new(_equipment.Id(), PlanName, (int)_period.Value, _unit.Value<MaintenancePeriodUnit>(),
        _priority.Value<Priority>(), (int)_duration.Value, DateOnly.FromDateTime(ByHour ? DateTime.Today : _due.DateTime),
        ByHour ? _hours.Value : 0, ByHour ? _nextHours.Value : null);

    public UpdateMaintenancePlanCommand Update(int id) => new(id, PlanName, (int)_period.Value, _unit.Value<MaintenancePeriodUnit>(),
        _priority.Value<Priority>(), (int)_duration.Value, DateOnly.FromDateTime(_due.DateTime));
}
