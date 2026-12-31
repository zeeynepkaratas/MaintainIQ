using System.ComponentModel;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Tile;
using DevExpress.XtraTab;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Domain.ValueObjects;
using MaintainIQ.Services.Inventory;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.Technicians;
using MaintainIQ.Services.WorkOrders;

namespace MaintainIQ.UI;

[Flags]
internal enum OrderAction
{
    None = 0, Assign = 1, Start = 2, AddPart = 4, Wait = 8, Resume = 16, Complete = 32, Close = 64, Reopen = 128, Cancel = 256, Comment = 512
}

internal sealed class WorkOrderPresenter(IWorkOrderService orders, ITechnicianService technicians, IInventoryService inventory,
    IPermissionService permissions, ICurrentUser user)
{
    public bool OnlyOwn => user.Role == UserRole.Technician;
    public bool CanAssign => permissions.HasPermission(Permission.AssignWorkOrder);
    public bool CanExecute => permissions.HasPermission(Permission.ExecuteOwnWorkOrder);
    public bool CanClose => permissions.HasPermission(Permission.CloseReopenCancelWorkOrder);
    public bool CanPrint => permissions.HasPermission(Permission.ViewPlantAnalytics);

    public Task<IReadOnlyList<WorkOrderListItemDto>> LoadAsync(bool openOnly) => orders.GetListAsync(openOnly
        ? new WorkOrderFilter(OpenOnly: true)
        : new WorkOrderFilter(From: DateOnly.FromDateTime(DateTime.Today.AddYears(-1))));
    public Task<WorkOrderDetail> DetailAsync(int id) => orders.GetDetailAsync(id);
    public Task<IReadOnlyList<Technician>> TechniciansAsync() => technicians.GetAllAsync();
    public Task<IReadOnlyList<PartOption>> PartsAsync() => inventory.GetOptionsAsync();
    public Task AssignAsync(int id, int technician, DateRange window, bool approve) => orders.AssignAsync(id, technician, window, approve);
    public Task StartAsync(int id) => orders.StartAsync(id);
    public Task AddPartAsync(int id, int part, decimal quantity) => orders.AddPartAsync(id, part, quantity);
    public Task WaitAsync(int id, string reason) => orders.RequestPartsAsync(id, reason);
    public Task ResumeAsync(int id) => orders.ResumeAsync(id);
    public Task CompleteAsync(int id, int minutes) => orders.CompleteAsync(id, minutes);
    public Task CloseAsync(int id) => orders.CloseAsync(id);
    public Task ReopenAsync(int id, string reason) => orders.ReopenAsync(id, reason);
    public Task CancelAsync(int id, string reason) => orders.CancelAsync(id, reason);
    public Task CommentAsync(int id, string text) => orders.AddCommentAsync(id, text);

    /// <summary>Durum, rol ve sahipliğe göre etkin eylemler. Kesin kontrol domain ve servistedir.</summary>
    public OrderAction Allowed(WorkOrderListItemDto? order)
    {
        if (order is null) return OrderAction.None;
        var execute = CanExecute && (!OnlyOwn || order.AssignedTechnicianId == user.PersonId);
        var result = OrderAction.None;
        void Add(bool condition, OrderAction action) { if (condition) result |= action; }
        Add(CanAssign && order.Status is (WorkOrderStatus.Created or WorkOrderStatus.Assigned), OrderAction.Assign);
        Add(execute && order.Status == WorkOrderStatus.Assigned, OrderAction.Start);
        Add(execute && order.Status is (WorkOrderStatus.InProgress or WorkOrderStatus.WaitingForParts), OrderAction.AddPart);
        Add(execute && order.Status == WorkOrderStatus.InProgress, OrderAction.Wait | OrderAction.Complete);
        Add(execute && order.Status == WorkOrderStatus.WaitingForParts, OrderAction.Resume);
        Add(CanClose && order.Status == WorkOrderStatus.Completed, OrderAction.Close | OrderAction.Reopen);
        Add(CanClose && order.Status < WorkOrderStatus.Completed, OrderAction.Cancel);
        Add(execute && order.Status is not (WorkOrderStatus.Closed or WorkOrderStatus.Cancelled), OrderAction.Comment);
        return result;
    }
}

internal sealed class WorkOrderRow(WorkOrderListItemDto item)
{
    [Browsable(false)] public WorkOrderListItemDto Item => item;
    [Browsable(false)] public int Id => item.Id;
    [DisplayName("Öncelik")] public string Priority => UiLabels.Priority(item.Priority);
    [DisplayName("İş emri")] public string Number => item.Number;
    [DisplayName("Ekipman")] public string Equipment => item.EquipmentName;
    [DisplayName("Durum")] public string Status => UiLabels.WorkOrder(item.Status);
    [DisplayName("Tür")] public string Kind => item.IsPreventive ? "Planlı" : "Düzeltici";
    [DisplayName("Teknisyen")] public string Technician => item.TechnicianName ?? "Atanmadı";
    [DisplayName("Planlanan başlangıç")] public DateTime? PlannedStart => item.PlannedStartAt?.LocalDateTime;
    [DisplayName("Planlanan bitiş")] public DateTime? PlannedEnd => item.PlannedEndAt?.LocalDateTime;
    [DisplayName("Oluşturma")] public DateTime Created => item.CreatedAt.LocalDateTime;
    [DisplayName("Açıklama")] public string Description => item.Description;

    public static ListGrid Marks(ListGrid grid) => grid
        .Mark<WorkOrderRow>(nameof(Status), x => UiColors.Of(x.Item.Status))
        .Mark<WorkOrderRow>(nameof(Priority), x => UiColors.Of(x.Item.Priority));
}

internal sealed class WorkOrderForm : ModuleForm, IRecordModule
{
    private readonly WorkOrderPresenter _presenter;
    private readonly ReportPresenter _reports;
    private readonly ListGrid _grid;
    private readonly GridControl _board = new() { Dock = DockStyle.Fill, Visible = false };
    private readonly ComboBoxEdit _scope = UiEditors.Combo([new Option<bool>(true, "Açık iş emirleri"), new Option<bool>(false, "Son 12 ayın tümü")]);
    private readonly Label _title = new() { Dock = DockStyle.Top, Height = 46, Padding = new Padding(16, 12, 12, 0), Font = new Font("Segoe UI", 14, FontStyle.Bold), ForeColor = UiColors.Ink, AutoEllipsis = true };
    private readonly Label _facts = new() { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 12, 0), Font = new Font("Segoe UI", 10), ForeColor = UiColors.Ink, BackColor = Color.White };
    private readonly ListGrid _parts = new(compact: true);
    private readonly ListGrid _history = new(compact: true);
    private readonly ListGrid _comments = new(compact: true);
    private readonly Dictionary<OrderAction, SimpleButton> _actions = [];
    private WorkOrderListItemDto? _selected;
    private int? _pending;
    private int _version;

    public WorkOrderForm(WorkOrderPresenter presenter, ReportPresenter reports, ICurrentUser user)
    {
        _presenter = presenter;
        _reports = reports;
        Text = "İş emirleri";
        Heading.Title = presenter.OnlyOwn ? "İş emirlerim" : "İş emri yönetimi";
        Heading.Subtitle = "Atamadan kapanışa her adım, parça kullanımı ve geçmişiyle tek yerde.";
        _grid = WorkOrderRow.Marks(new ListGrid(GridLayoutFile.PathFor(user.UserAccountId, "work-orders")));
        BuildBoard();
        var tabs = new XtraTabControl { Dock = DockStyle.Fill };
        foreach (var (caption, control) in new (string, Control)[] { ("Genel", _facts), ("Parçalar", _parts), ("Geçmiş", _history), ("Yorumlar", _comments) })
        {
            var page = new XtraTabPage { Text = caption };
            page.Controls.Add(control);
            tabs.TabPages.Add(page);
        }
        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1200, 500), SplitterDistance = 800, SplitterWidth = 8, BackColor = UiColors.Line, FixedPanel = FixedPanel.Panel2 };
        split.Panel2.BackColor = Color.White;
        split.Panel1.Controls.Add(_grid);
        split.Panel1.Controls.Add(_board);
        split.Panel2.Controls.Add(tabs);
        split.Panel2.Controls.Add(_title);
        Controls.Add(split);
        UiDesign.KeepRight(split, this, 380);
        var filters = new FilterBar().Field("Kapsam", _scope, 190);
        Controls.Add(filters);
        Controls.SetChildIndex(filters, Controls.GetChildIndex(Toolbar));
        split.BringToFront();
        _scope.SelectedIndexChanged += async (_, _) => await ExecuteAsync(ReloadAsync);
        _grid.View.FocusedRowChanged += async (_, _) => await SelectAsync((_grid.Current<WorkOrderRow>())?.Item);

        Action("Yenile (F5)", ReloadAsync);
        Action("Liste / pano", () => { _board.Visible = !_board.Visible; _grid.Visible = !_board.Visible; return Task.CompletedTask; }, icon: "overview");
        Add(OrderAction.Assign, "Ata", "people", AssignAsync, presenter.CanAssign);
        Add(OrderAction.Start, "Başlat", "play", () => RunAsync(presenter.StartAsync, "İş başlatıldı"), presenter.CanExecute);
        Add(OrderAction.AddPart, "Parça ekle", "stock", AddPartAsync, presenter.CanExecute);
        Add(OrderAction.Wait, "Parça bekle", "plan", () => ReasonAsync("Parça bekleme nedeni", presenter.WaitAsync, "Parça bekleniyor"), presenter.CanExecute);
        Add(OrderAction.Resume, "Devam et", "play", () => RunAsync(presenter.ResumeAsync, "İşe devam ediliyor"), presenter.CanExecute);
        Add(OrderAction.Complete, "Tamamla", "check", CompleteAsync, presenter.CanExecute, true);
        Add(OrderAction.Close, "Kapat", "check", () => RunAsync(presenter.CloseAsync, "İş emri kapatıldı"), presenter.CanClose);
        Add(OrderAction.Reopen, "Yeniden aç", "refresh", () => ReasonAsync("Yeniden açma gerekçesi", presenter.ReopenAsync, "İş emri yeniden açıldı"), presenter.CanClose);
        Add(OrderAction.Cancel, "İptal et", "close", () => ReasonAsync("İptal gerekçesi", presenter.CancelAsync, "İş emri iptal edildi"), presenter.CanClose);
        Add(OrderAction.Comment, "Yorum ekle", "comment", () => ReasonAsync("Yorum", presenter.CommentAsync, "Yorum eklendi", 2000), presenter.CanExecute);
        Action("İş emri formu", async () => await _reports.PreviewWorkOrderAsync(this, Selected().Id), presenter.CanPrint, "report");
        ListActions(_grid, "IsEmirleri");
        UpdateActions();
    }

    private void Add(OrderAction action, string text, string icon, Func<Task> run, bool visible, bool primary = false) =>
        _actions[action] = Action(text, run, visible, icon, primary);

    private WorkOrderListItemDto Selected() => _selected ?? throw new DomainValidationException("Önce bir iş emri seçin.");

    public async Task ShowRecordAsync(int id)
    {
        _pending = id;
        if (IsHandleCreated && _grid.DataSource is not null) await ExecuteAsync(ReloadAsync);
    }

    protected override async Task LoadAsync()
    {
        var rows = await _presenter.LoadAsync(_scope.Value<bool>());
        if (IsDisposed) return;
        var now = DateTimeOffset.Now;
        Metrics.Set(
            new("ATAMA BEKLEYEN", rows.Count(x => x.Status == WorkOrderStatus.Created).ToString(), "Teknisyen atanmamış iş emirleri", UiColors.Amber),
            new("DEVAM EDEN", rows.Count(x => x.Status == WorkOrderStatus.InProgress).ToString(), "Şu anda üzerinde çalışılan işler", UiColors.Teal),
            new("PARÇA BEKLEYEN", rows.Count(x => x.Status == WorkOrderStatus.WaitingForParts).ToString(), "Stok girişi beklenen işler", UiColors.Amber),
            new("PLANI GEÇEN", rows.Count(x => x.Status < WorkOrderStatus.Completed && x.PlannedEndAt < now).ToString(), "Planlanan bitişi geçmiş açık işler", UiColors.Red));
        var items = rows.Select(x => new WorkOrderRow(x)).ToArray();
        _grid.Bind(items, firstTime: view =>
        {
            foreach (var field in new[] { nameof(WorkOrderRow.PlannedEnd), nameof(WorkOrderRow.Created), nameof(WorkOrderRow.Description), nameof(WorkOrderRow.Kind) }) view.Columns[field].Visible = false;
            foreach (var (field, width) in new[] { (nameof(WorkOrderRow.Priority), 115), (nameof(WorkOrderRow.Number), 170), (nameof(WorkOrderRow.Equipment), 210), (nameof(WorkOrderRow.Status), 150), (nameof(WorkOrderRow.Technician), 140), (nameof(WorkOrderRow.PlannedStart), 140) })
                view.Columns[field].Width = width;
        });
        _board.DataSource = items;
        ShowEmpty(rows.Count == 0, _presenter.OnlyOwn ? "Size atanmış açık iş yok" : "Açık iş emri yok",
            _presenter.OnlyOwn ? "Yeni bir iş atandığında burada görünür." : "Arızalar ekranından iş emri oluşturabilir veya bakım motorunu çalıştırabilirsiniz.");
        if (_pending is int id)
        {
            _pending = null;
            if (!_grid.Select<WorkOrderRow>(x => x.Id == id) && _scope.Value<bool>()) { _pending = id; _scope.SelectedIndex = 1; await LoadAsync(); return; }
        }
        Status.Text = $"{rows.Count} iş emri";
        await SelectAsync(_grid.Current<WorkOrderRow>()?.Item);
    }

    private async Task SelectAsync(WorkOrderListItemDto? order)
    {
        var version = ++_version;
        _selected = order;
        UpdateActions();
        _title.Text = order?.Number ?? "İş emri seçin";
        _facts.Text = order is null ? "" : Facts(order);
        _parts.DataSource = _history.DataSource = _comments.DataSource = null;
        if (order is null) return;
        try
        {
            var detail = await _presenter.DetailAsync(order.Id);
            if (IsDisposed || version != _version) return;
            _parts.Bind(detail.Parts.Select(x => new PartLine($"{x.Code} • {x.Name}", x.Quantity, x.StockQuantity, x.UnitCost * x.Quantity, x.Currency)).ToArray(), null);
            _history.Bind(detail.History.Select(x => new HistoryLine(x.ChangedAt.LocalDateTime, UiLabels.WorkOrder(x.ToStatus), x.ChangedBy, x.Reason)).ToArray(), null);
            _comments.Bind(detail.Comments.Select(x => new CommentLine(x.CreatedAt.LocalDateTime, x.Author, x.Text)).ToArray(), null);
        }
        catch (Exception exception) { if (!IsDisposed && version == _version) UiErrors.Show(exception); }
    }

    private static string Facts(WorkOrderListItemDto x) =>
        $"EKİPMAN\n{x.EquipmentCode} • {x.EquipmentName}\n\nDURUM\n{UiLabels.WorkOrder(x.Status)}\n\n" +
        $"ÖNCELİK / TÜR\n{UiLabels.Priority(x.Priority)} • {(x.IsPreventive ? "Planlı bakım" : "Düzeltici")}\n\nTEKNİSYEN\n{x.TechnicianName ?? "Atanmadı"}\n\n" +
        $"PLAN\n{(x.PlannedStartAt is null ? "Planlanmadı" : $"{x.PlannedStartAt.Value.LocalDateTime:dd.MM.yyyy HH:mm} – {x.PlannedEndAt?.LocalDateTime:dd.MM.yyyy HH:mm}")}\n\n" +
        $"İŞÇİLİK\n{(x.LaborMinutes == 0 ? "Girilmedi" : $"{x.LaborMinutes} dakika")}\n\nAÇIKLAMA\n{x.Description}";

    private void UpdateActions()
    {
        var allowed = _presenter.Allowed(_selected);
        foreach (var (action, button) in _actions) button.Enabled = allowed.HasFlag(action);
    }

    private Task RunAsync(Func<int, Task> action, string message)
    {
        var order = Selected();
        return SaveAsync(() => action(order.Id), message, order.Number);
    }

    private async Task ReasonAsync(string caption, Func<int, string, Task> action, string message, int maxLength = 1000)
    {
        var order = Selected();
        using var dialog = new TextDialog($"{order.Number} • {caption}", caption + " *", $"{caption} zorunludur.", maxLength);
        if (dialog.ShowDialog(this) == DialogResult.OK) await SaveAsync(() => action(order.Id, dialog.Value), message, order.Number);
    }

    private async Task AssignAsync()
    {
        var order = Selected();
        var start = order.PlannedStartAt?.LocalDateTime ?? NextWorkHour(DateTime.Now);
        var hours = order is { PlannedStartAt: { } from, PlannedEndAt: { } to } ? (decimal)(to - from).TotalHours : 2m;
        using var dialog = new AssignDialog(order.Number, await _presenter.TechniciansAsync(), order.AssignedTechnicianId, start, Math.Round(hours, 2));
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await SaveAsync(() => AssignWithApprovalAsync(this, _presenter, order.Id, dialog.TechnicianId, dialog.Window), "İş emri atandı", order.Number);
    }

    /// <summary>BR-12: çakışma varsa kullanıcı onayı alınır ve onaylı olarak yeniden denenir.</summary>
    internal static async Task AssignWithApprovalAsync(IWin32Window owner, WorkOrderPresenter presenter, int id, int technicianId, DateRange window)
    {
        try { await presenter.AssignAsync(id, technicianId, window, false); }
        catch (BusinessRuleException exception) when (exception.RuleCode == "BR-12")
        {
            if (XtraMessageBox.Show(owner, "Teknisyenin bu saatlerde başka bir işi var. Çakışmayı onaylayıp yine de atamak istiyor musunuz?",
                "Atama çakışması", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                throw new DomainValidationException("Atama yapılmadı.");
            await presenter.AssignAsync(id, technicianId, window, true);
        }
    }

    internal static DateTime NextWorkHour(DateTime now)
    {
        var next = now.Date.AddHours(now.Hour + 1);
        if (next.Hour < 8 && next.Date == now.Date) next = next.Date.AddHours(8);
        else if (next.Hour >= 17 || next.Date > now.Date) next = now.Date.AddDays(1).AddHours(8);
        while (next.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) next = next.Date.AddDays(1).AddHours(8);
        return next;
    }

    private async Task AddPartAsync()
    {
        var order = Selected();
        using var dialog = new AddPartDialog(await _presenter.PartsAsync());
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await SaveAsync(() => _presenter.AddPartAsync(order.Id, dialog.PartId, dialog.Quantity), "Parça eklendi", order.Number);
    }

    private async Task CompleteAsync()
    {
        var order = Selected();
        var elapsed = order.ActualStartAt is { } start ? (decimal)Math.Ceiling((DateTimeOffset.Now - start).TotalMinutes) : 60m;
        using var dialog = new NumberDialog($"{order.Number} • Tamamla", "İşçilik (dakika) *", Math.Clamp(elapsed, 1, 10_000), 1, 100_000);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await SaveAsync(() => _presenter.CompleteAsync(order.Id, (int)dialog.Value), "İş emri tamamlandı", order.Number);
    }

    // Durum gruplu pano (F-20): karta tıklamak listedeki kaydı ve ayrıntısını seçer.
    private void BuildBoard()
    {
        var view = new TileView(_board);
        _board.MainView = view;
        foreach (var field in new[] { nameof(WorkOrderRow.Status), nameof(WorkOrderRow.Number), nameof(WorkOrderRow.Equipment), nameof(WorkOrderRow.Technician), nameof(WorkOrderRow.Priority), nameof(WorkOrderRow.Id) })
            view.Columns.AddVisible(field);
        view.ColumnSet.GroupColumn = view.Columns[nameof(WorkOrderRow.Status)];
        view.OptionsTiles.LayoutMode = TileViewLayoutMode.Kanban;
        view.Appearance.Group.Font = new Font("Segoe UI", 11, FontStyle.Bold);
        // Sütunlar alfabetik değil iş akışı sırasındadır.
        foreach (var status in Enum.GetValues<WorkOrderStatus>()) view.OptionsKanban.Groups.Add(new KanbanGroup { GroupValue = UiLabels.WorkOrder(status) });
        view.OptionsTiles.Orientation = Orientation.Horizontal;
        view.OptionsTiles.ItemSize = new Size(220, 118);
        view.OptionsTiles.Padding = new Padding(12);
        view.OptionsDragDrop.AllowDrag = false;
        view.Appearance.ItemNormal.BackColor = Color.White;
        view.Appearance.ItemNormal.BorderColor = UiColors.Line;
        view.Appearance.ItemNormal.ForeColor = UiColors.Ink;
        foreach (var (field, y, size, bold) in new[] { (nameof(WorkOrderRow.Equipment), 0, 10f, true), (nameof(WorkOrderRow.Number), 24, 8f, false), (nameof(WorkOrderRow.Technician), 50, 9f, false), (nameof(WorkOrderRow.Priority), 74, 9f, true) })
        {
            var element = new TileViewItemElement { Column = view.Columns[field], TextAlignment = TileItemContentAlignment.Manual, TextLocation = new Point(0, y) };
            element.Appearance.Normal.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            element.Appearance.Normal.Options.UseFont = true;
            element.Width = 196;
            element.Height = 22;
            element.Appearance.Normal.TextOptions.WordWrap = DevExpress.Utils.WordWrap.NoWrap;
            element.Appearance.Normal.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
            element.Appearance.Normal.Options.UseTextOptions = true;
            view.TileTemplate.Add(element);
        }
        view.ItemCustomize += (_, e) =>
        {
            if (view.GetRow(e.RowHandle) is WorkOrderRow row && e.Item.Elements.Count > 3)
                e.Item.Elements[3].Appearance.Normal.ForeColor = UiColors.Of(row.Item.Priority);
        };
        view.ItemClick += (_, e) => { if (view.GetRow(e.Item.RowHandle) is WorkOrderRow row) _grid.Select<WorkOrderRow>(x => x.Id == row.Id); };
    }

    private sealed class PartLine(string part, decimal quantity, decimal stock, decimal cost, string currency)
    {
        [DisplayName("Parça")] public string Part => part;
        [DisplayName("Miktar")] public decimal Quantity => quantity;
        [DisplayName("Stok")] public decimal Stock => stock;
        [DisplayName("Tutar")] public string Cost => $"{cost:N2} {currency}";
    }

    private sealed class HistoryLine(DateTime at, string status, string by, string? reason)
    {
        [DisplayName("Zaman")] public DateTime At => at;
        [DisplayName("Durum")] public string Status => status;
        [DisplayName("Kişi")] public string By => by;
        [DisplayName("Gerekçe")] public string? Reason => reason;
    }

    private sealed class CommentLine(DateTime at, string author, string text)
    {
        [DisplayName("Zaman")] public DateTime At => at;
        [DisplayName("Kişi")] public string Author => author;
        [DisplayName("Yorum")] public string Text => text;
    }
}
