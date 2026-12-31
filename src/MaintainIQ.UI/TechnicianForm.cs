using System.ComponentModel;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.Technicians;
using MaintainIQ.Services.WorkOrders;

namespace MaintainIQ.UI;

internal sealed class TechnicianPresenter(ITechnicianService technicians, IWorkOrderService orders)
{
    public Task<IReadOnlyList<Technician>> LoadAsync() => technicians.GetAllAsync();
    public Task<IReadOnlyList<WorkOrderListItemDto>> OpenOrdersAsync() => orders.GetListAsync(new WorkOrderFilter(OpenOnly: true));
    public Task CreateAsync(CreateTechnicianCommand command) => technicians.CreateAsync(command);
    public Task UpdateAsync(int id, string first, string last, string? specialty) => technicians.UpdateAsync(id, first, last, specialty);
    public Task SetActiveAsync(int id, bool active) => active ? technicians.ActivateAsync(id) : technicians.DeactivateAsync(id);
}

internal sealed class TechnicianForm : ModuleForm
{
    private readonly TechnicianPresenter _presenter;
    private readonly ListGrid _grid;
    private readonly ListGrid _orders = WorkOrderRow.Marks(new ListGrid(compact: true));
    private readonly ChartControl _chart = UiCharts.Create();
    private readonly Card _chartCard;
    private readonly Card _ordersCard;
    private IReadOnlyList<WorkOrderListItemDto> _open = [];
    private IReadOnlySet<int> _conflicts = new HashSet<int>();

    public TechnicianForm(TechnicianPresenter presenter, ICurrentUser user, Navigator navigator)
    {
        _presenter = presenter;
        Text = "Teknisyenler";
        Heading.Title = "Teknisyen yönetimi";
        Heading.Subtitle = "Uzmanlık, iş yükü ve çakışan planları birlikte değerlendirin.";
        _grid = new ListGrid(GridLayoutFile.PathFor(user.UserAccountId, "technicians"))
            .Mark<Row>(nameof(Row.State), x => x.Item.IsActive ? UiColors.Series1 : UiColors.Muted)
            .Mark<Row>(nameof(Row.Conflicts), x => x.Conflicts > 0 ? UiColors.Red : null);
        _chartCard = new Card("İş yükü", "Aktif teknisyenlerin açık iş emri sayısı", _chart);
        _ordersCard = new Card("Açık iş emirleri", "Seçili teknisyen • ⚠ çakışan plan", _orders);
        var detail = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, BackColor = UiColors.Canvas };
        detail.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        detail.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        detail.Controls.Add(_chartCard, 0, 0);
        detail.Controls.Add(_ordersCard, 0, 1);
        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1200, 500), SplitterDistance = 660, SplitterWidth = 6, BackColor = UiColors.Canvas };
        split.Panel1.Controls.Add(_grid);
        split.Panel2.Controls.Add(detail);
        Controls.Add(split);
        split.BringToFront();
        _grid.View.FocusedRowChanged += (_, _) => ShowOrders();
        _orders.RowOpened += (_, row) => navigator.Open<WorkOrderForm>(((WorkOrderRow)row).Id);
        Action("Yenile (F5)", ReloadAsync);
        Action("Yeni teknisyen", () => EditAsync(null), icon: "add", primary: true);
        Action("Düzenle", () => EditAsync(Selected()));
        Action("Aktif / pasif", ToggleAsync, icon: "people");
        ListActions(_grid, "Teknisyenler");
        NewRecord = () => EditAsync(null);
    }

    private Technician Selected() => _grid.Current<Row>()?.Item ?? throw new DomainValidationException("Önce bir teknisyen seçin.");

    protected override async Task LoadAsync()
    {
        var technicians = await _presenter.LoadAsync();
        var open = await _presenter.OpenOrdersAsync();
        if (IsDisposed) return;
        _open = open;
        _conflicts = ScheduleConflicts.Find(open);
        var byTechnician = open.Where(x => x.AssignedTechnicianId is not null).ToLookup(x => x.AssignedTechnicianId!.Value);
        _grid.Bind(technicians.Select(x => new Row(x, byTechnician[x.Id].Count(), byTechnician[x.Id].Count(o => _conflicts.Contains(o.Id)))).ToArray());
        var active = technicians.Where(x => x.IsActive).ToArray();
        Metrics.Set(new("AKTİF TEKNİSYEN", active.Length.ToString(), $"Toplam {technicians.Count} kayıt", UiColors.Teal),
            new("AÇIK ATAMA", byTechnician.Sum(x => x.Count()).ToString(), "Teknisyenlere atanmış açık işler", UiColors.Teal),
            new("ATAMA BEKLEYEN", open.Count(x => x.AssignedTechnicianId is null).ToString(), "Henüz sahibi olmayan işler", UiColors.Amber),
            new("PLAN ÇAKIŞMASI", _conflicts.Count.ToString(), "Saatleri çakışan iş emirleri", UiColors.Red));
        _chartCard.SetMessage(active.Length == 0 ? "Aktif teknisyen yok." : null);
        UiCharts.Bars(_chart, false, true, true, "0", new UiCharts.SeriesData("Açık iş", UiColors.Series1,
            active.Select(x => (x.FullName, (double)byTechnician[x.Id].Count())).OrderByDescending(x => x.Item2).Take(12).ToArray()));
        ShowEmpty(technicians.Count == 0, "Henüz teknisyen yok", "“Yeni teknisyen” ile ekleyin. Oturum açması için Yönetim ekranından hesap bağlayın.");
        Status.Text = $"{technicians.Count} teknisyen";
        ShowOrders();
    }

    private void ShowOrders()
    {
        var id = _grid.Current<Row>()?.Id;
        var rows = _open.Where(x => id is not null && x.AssignedTechnicianId == id).OrderBy(x => x.PlannedStartAt ?? DateTimeOffset.MaxValue).ToArray();
        _ordersCard.SetMessage(id is null ? "Bir teknisyen seçin." : rows.Length == 0 ? "Bu teknisyenin açık işi yok." : null);
        _orders.Bind(rows.Select(x => new WorkOrderRow(x)).ToArray(), firstTime: view =>
        {
            foreach (DevExpress.XtraGrid.Columns.GridColumn column in view.Columns)
                column.Visible = column.FieldName is nameof(WorkOrderRow.Equipment) or nameof(WorkOrderRow.Status) or nameof(WorkOrderRow.PlannedStart);
            view.CustomColumnDisplayText += (_, e) =>
            {
                if (e.Column.FieldName == nameof(WorkOrderRow.PlannedStart) && e.ListSourceRowIndex >= 0
                    && (view.DataSource as IReadOnlyList<WorkOrderRow>)?[e.ListSourceRowIndex] is { } row && _conflicts.Contains(row.Id))
                    e.DisplayText = "⚠ " + e.DisplayText;
            };
        });
    }

    private async Task EditAsync(Technician? item)
    {
        using var dialog = new TechnicianEditor(item);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var c = dialog.Command;
        await SaveAsync(() => item is null ? _presenter.CreateAsync(c) : _presenter.UpdateAsync(item.Id, c.FirstName, c.LastName, c.Specialty),
            item is null ? "Teknisyen eklendi" : "Teknisyen güncellendi", $"{c.FirstName} {c.LastName}");
    }

    private async Task ToggleAsync()
    {
        var item = Selected();
        if (Confirm($"{item.FullName} {(item.IsActive ? "pasifleştirilsin" : "yeniden etkinleştirilsin")} mi?", "Teknisyen durumu"))
            await SaveAsync(() => _presenter.SetActiveAsync(item.Id, !item.IsActive), "Durum güncellendi", item.FullName);
    }

    private sealed class Row(Technician item, int open, int conflicts)
    {
        [Browsable(false)] public Technician Item => item;
        [Browsable(false)] public int Id => item.Id;
        [DisplayName("Personel no")] public string Number => item.EmployeeNumber;
        [DisplayName("Ad soyad")] public string Name => item.FullName;
        [DisplayName("Uzmanlık")] public string Specialty => item.Specialty ?? "—";
        [DisplayName("Durum")] public string State => item.IsActive ? "Aktif" : "Pasif";
        [DisplayName("Açık iş")] public int Open => open;
        [DisplayName("Çakışma")] public int Conflicts => conflicts;
    }
}

internal sealed class TechnicianEditor : EditDialog
{
    private readonly TextEdit _number = new();
    private readonly TextEdit _first = new();
    private readonly TextEdit _last = new();
    private readonly TextEdit _specialty = new();
    public CreateTechnicianCommand Command => new(_number.Text.Trim(), _first.Text.Trim(), _last.Text.Trim(), _specialty.Text.Trim() is { Length: > 0 } text ? text : null);
    public TechnicianEditor(Technician? item) : base(item is null ? "Yeni teknisyen" : "Teknisyeni düzenle")
    {
        _number.Text = item?.EmployeeNumber ?? "";
        _number.ReadOnly = item is not null;
        _first.Text = item?.FirstName ?? "";
        _last.Text = item?.LastName ?? "";
        _specialty.Text = item?.Specialty ?? "";
        Field("Personel no *", _number);
        Field("Ad *", _first);
        Field("Soyad *", _last);
        Field("Uzmanlık", _specialty);
        Rule(_number, FieldRule.Text("Personel numarası zorunludur.", 30));
        Rule(_first, FieldRule.Text("Ad zorunludur.", 80));
        Rule(_last, FieldRule.Text("Soyad zorunludur.", 80));
        Rule(_specialty, new FieldRule(value => (value?.ToString()?.Trim().Length ?? 0) > 120 ? "En fazla 120 karakter girilebilir." : null));
    }
}
