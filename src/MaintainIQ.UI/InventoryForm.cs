using System.ComponentModel;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.ValueObjects;
using MaintainIQ.Services.Analytics;
using MaintainIQ.Services.Inventory;
using MaintainIQ.Services.Security;

namespace MaintainIQ.UI;

internal sealed class InventoryPresenter(IInventoryService inventory, KpiOptions kpi)
{
    public string Currency => kpi.Currency;
    public Task<IReadOnlyList<SparePart>> PartsAsync() => inventory.GetAllAsync();
    public Task<IReadOnlyList<StockMovement>> MovementsAsync() => inventory.GetMovementsAsync();
    public Task<IReadOnlyList<Supplier>> SuppliersAsync() => inventory.GetSuppliersAsync();
    public Task CreateAsync(SparePartCommand command) => inventory.CreatePartAsync(command);
    public Task UpdateAsync(int id, string name, decimal minimum, int? supplier) => inventory.UpdatePartAsync(id, name, minimum, supplier);
    public Task ReceiveAsync(int id, decimal quantity, Money cost) => inventory.ReceiveAsync(id, quantity, cost);
    public Task AdjustAsync(int id, decimal quantity, string reason) => inventory.AdjustAsync(id, quantity, reason);
    public Task CreateSupplierAsync(SupplierCommand command) => inventory.CreateSupplierAsync(command);
    public Task UpdateSupplierAsync(int id, SupplierCommand command) => inventory.UpdateSupplierAsync(id, command);
}

internal sealed class PartRow(SparePart part, string supplier)
{
    [Browsable(false)] public SparePart Part => part;
    [Browsable(false)] public int Id => part.Id;
    [DisplayName("Kod")] public string Code => part.Code;
    [DisplayName("Parça")] public string Name => part.Name;
    [DisplayName("Durum")] public string State => part.IsBelowMinimum ? "Minimum altında" : "Yeterli";
    [DisplayName("Stok")] public decimal Stock => part.StockQuantity;
    [DisplayName("Minimum")] public decimal Minimum => part.MinimumStock;
    [DisplayName("Birim maliyet")] public decimal UnitCost => part.UnitCost.Amount;
    [DisplayName("Para birimi")] public string Currency => part.UnitCost.Currency;
    [DisplayName("Tedarikçi")] public string Supplier => supplier;
}

internal sealed class InventoryForm : ModuleForm, IRecordModule
{
    private readonly InventoryPresenter _presenter;
    private readonly ListGrid _grid;
    private readonly ListGrid _movements = new(compact: true);
    private readonly ChartControl _chart = UiCharts.Create();
    private readonly Card _chartCard;
    private readonly Card _movementCard;
    private IReadOnlyList<Supplier> _suppliers = [];
    private ILookup<int, StockMovement> _byPart = Array.Empty<StockMovement>().ToLookup(x => 0);
    private int? _pending;

    public InventoryForm(InventoryPresenter presenter, ICurrentUser user)
    {
        _presenter = presenter;
        Text = "Yedek parça";
        Heading.Title = "Yedek parça ve stok";
        Heading.Subtitle = "Kritik stoğu erken görün; her giriş, kullanım ve düzeltmenin kaydını izleyin.";
        _grid = new ListGrid(GridLayoutFile.PathFor(user.UserAccountId, "inventory"))
            .Mark<PartRow>(nameof(PartRow.State), x => x.Part.IsBelowMinimum ? UiColors.Red : UiColors.Series1);
        _chartCard = new Card("Stok seyri", "Seçili parçanın son 20 hareketinden sonraki miktarı", _chart);
        _movementCard = new Card("Hareketler", "Yeniden eskiye", _movements);
        var detail = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, BackColor = UiColors.Canvas };
        detail.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
        detail.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
        detail.Controls.Add(_chartCard, 0, 0);
        detail.Controls.Add(_movementCard, 0, 1);
        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(1200, 500), SplitterDistance = 740, SplitterWidth = 6, BackColor = UiColors.Canvas };
        split.Panel1.Controls.Add(_grid);
        split.Panel2.Controls.Add(detail);
        Controls.Add(split);
        split.BringToFront();
        _grid.View.FocusedRowChanged += (_, _) => ShowMovements();
        Action("Yenile (F5)", ReloadAsync);
        Action("Yeni parça", () => EditAsync(null), icon: "add", primary: true);
        Action("Düzenle", () => EditAsync(Selected()));
        Action("Stok girişi", ReceiveAsync, icon: "add");
        Action("Stok düzelt", AdjustAsync, icon: "edit");
        Action("Tedarikçiler", async () => { using var dialog = new SuppliersDialog(presenter); dialog.ShowDialog(this); await ReloadAsync(); }, icon: "people");
        ListActions(_grid, "YedekParca");
        NewRecord = () => EditAsync(null);
    }

    private SparePart Selected() => _grid.Current<PartRow>()?.Part ?? throw new DomainValidationException("Önce bir parça seçin.");

    public async Task ShowRecordAsync(int id)
    {
        _pending = id;
        if (_grid.DataSource is not null) await ExecuteAsync(ReloadAsync);
    }

    protected override async Task LoadAsync()
    {
        var parts = await _presenter.PartsAsync();
        var suppliers = await _presenter.SuppliersAsync();
        var movements = await _presenter.MovementsAsync();
        if (IsDisposed) return;
        _suppliers = suppliers;
        _byPart = movements.ToLookup(x => x.SparePartId);
        var names = suppliers.ToDictionary(x => x.Id, x => x.Name);
        _grid.Bind(parts.OrderByDescending(x => x.IsBelowMinimum).ThenBy(x => x.Code)
            .Select(x => new PartRow(x, x.SupplierId is int id ? names.GetValueOrDefault(id, "—") : "—")).ToArray(), firstTime: view =>
        {
            foreach (var (field, width) in new[] { (nameof(PartRow.Code), 100), (nameof(PartRow.Name), 220), (nameof(PartRow.State), 175), (nameof(PartRow.Stock), 70), (nameof(PartRow.Minimum), 80), (nameof(PartRow.UnitCost), 100), (nameof(PartRow.Supplier), 150) })
                view.Columns[field].Width = width;
            view.Columns[nameof(PartRow.Currency)].Visible = false;
        });
        if (_pending is int pending) { _pending = null; _grid.Select<PartRow>(x => x.Id == pending); }
        var month = DateTimeOffset.Now.AddDays(-30);
        Metrics.Set(new("PARÇA ÇEŞİDİ", parts.Count.ToString(), "Tanımlı yedek parça", UiColors.Teal),
            new("KRİTİK STOK", parts.Count(x => x.IsBelowMinimum).ToString(), "Minimum stoğun altındaki parçalar", UiColors.Red),
            new("SON 30 GÜN", movements.Count(x => x.CreatedAt >= month).ToString(), "Stok hareketi", UiColors.Teal),
            new("STOK DEĞERİ", string.Join(" + ", parts.GroupBy(x => x.UnitCost.Currency).Select(g => $"{g.Sum(x => x.StockQuantity * x.UnitCost.Amount):N0} {g.Key}").DefaultIfEmpty("—")), "Güncel birim maliyetle", UiColors.Teal));
        ShowEmpty(parts.Count == 0, "Yedek parça listeniz boş", "“Yeni parça” ile başlayın, sonra “Stok girişi” ile miktar ekleyin.");
        Status.Text = $"{parts.Count} parça • {suppliers.Count} tedarikçi";
        ShowMovements();
    }

    private void ShowMovements()
    {
        var part = _grid.Current<PartRow>()?.Part;
        var movements = part is null ? [] : _byPart[part.Id].OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToArray();
        var message = part is null ? "Bir parça seçin." : movements.Length == 0 ? "Bu parçanın henüz stok hareketi yok." : null;
        _chartCard.SetMessage(message);
        _movementCard.SetMessage(message);
        if (message is not null) return;
        UiCharts.Lines(_chart, "#,0.##", new UiCharts.SeriesData(part!.Name, UiColors.Series1,
            movements.Take(20).Reverse().Select((x, i) => ($"{i + 1}. {x.CreatedAt.LocalDateTime:dd.MM}", (double)x.ResultingQuantity)).ToArray()));
        _movements.Bind(movements.Select(x => new MovementRow(x)).ToArray(), null);
    }

    private async Task EditAsync(SparePart? part)
    {
        using var dialog = new PartEditor(part, _suppliers, _presenter.Currency);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await SaveAsync(() => part is null ? _presenter.CreateAsync(dialog.Command)
            : _presenter.UpdateAsync(part.Id, dialog.Command.Name, dialog.Command.MinimumStock, dialog.Command.SupplierId),
            part is null ? "Parça eklendi" : "Parça güncellendi", dialog.Command.Name);
    }

    private async Task ReceiveAsync()
    {
        var part = Selected();
        using var dialog = new ReceiveDialog(part);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await SaveAsync(() => _presenter.ReceiveAsync(part.Id, dialog.Quantity, new Money(dialog.UnitCost, part.UnitCost.Currency)), "Stok girişi yapıldı", part.Name);
    }

    private async Task AdjustAsync()
    {
        var part = Selected();
        using var dialog = new AdjustDialog(part);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await SaveAsync(() => _presenter.AdjustAsync(part.Id, dialog.Quantity, dialog.Reason), "Stok düzeltildi", part.Name);
    }

    private sealed class MovementRow(StockMovement item)
    {
        [DisplayName("Tarih")] public DateTime At => item.CreatedAt.LocalDateTime;
        [DisplayName("Tür")] public string Kind => UiLabels.Movement(item.Type);
        [DisplayName("Miktar")] public decimal Quantity => item.Quantity;
        [DisplayName("Sonuç")] public decimal Result => item.ResultingQuantity;
        [DisplayName("Gerekçe")] public string Reason => item.Reason;
    }
}

internal sealed class PartEditor : EditDialog
{
    private readonly TextEdit _code = new();
    private readonly TextEdit _name = new();
    private readonly SpinEdit _minimum;
    private readonly LookUpEdit _supplier;
    private readonly SpinEdit _cost;
    private readonly string _currency;
    public SparePartCommand Command => new(_code.Text.Trim(), _name.Text.Trim(), _minimum.Value, _supplier.Id() is var id && id > 0 ? id : null, new Money(_cost.Value, _currency));

    public PartEditor(SparePart? part, IEnumerable<Supplier> suppliers, string currency) : base(part is null ? "Yeni parça" : "Parçayı düzenle")
    {
        _currency = part?.UnitCost.Currency ?? currency;
        _code.Text = part?.Code ?? "";
        _code.ReadOnly = part is not null;
        _name.Text = part?.Name ?? "";
        _minimum = UiEditors.Number(part?.MinimumStock ?? 0, 0, 1_000_000, 2);
        _supplier = UiEditors.Lookup(suppliers.Where(x => x.IsActive || x.Id == part?.SupplierId).Select(x => new Option<int>(x.Id, x.Name))
            .Prepend(new Option<int>(0, "— Tedarikçi yok —")), part?.SupplierId ?? 0, "— Tedarikçi yok —");
        _cost = UiEditors.Number(part?.UnitCost.Amount ?? 0, 0, 100_000_000, 2);
        _cost.Enabled = part is null;
        Field("Kod *", _code);
        Field("Ad *", _name);
        Field("Minimum stok *", _minimum);
        Field("Tedarikçi", _supplier);
        Field($"Birim maliyet ({_currency})", _cost);
        Rule(_code, FieldRule.Text("Parça kodu zorunludur.", 50));
        Rule(_name, FieldRule.Text("Parça adı zorunludur.", 160));
    }
}

internal sealed class ReceiveDialog : EditDialog
{
    private readonly SpinEdit _quantity = UiEditors.Number(1, 0.01m, 1_000_000, 2);
    private readonly SpinEdit _cost;
    public decimal Quantity => _quantity.Value;
    public decimal UnitCost => _cost.Value;
    public ReceiveDialog(SparePart part) : base($"{part.Code} • Stok girişi")
    {
        _cost = UiEditors.Number(part.UnitCost.Amount, 0, 100_000_000, 2);
        Field("Giriş miktarı *", _quantity);
        Field($"Birim maliyet ({part.UnitCost.Currency}) *", _cost);
    }
}

internal sealed class AdjustDialog : EditDialog
{
    private readonly SpinEdit _quantity;
    private readonly MemoEdit _reason = new();
    public decimal Quantity => _quantity.Value;
    public string Reason => _reason.Text.Trim();
    public AdjustDialog(SparePart part) : base($"{part.Code} • Stok düzelt")
    {
        _quantity = UiEditors.Number(part.StockQuantity, 0, 1_000_000, 2);
        Field("Sayılan miktar *", _quantity);
        Field("Gerekçe *", _reason);
        Rule(_reason, FieldRule.Text("Düzeltme gerekçesi zorunludur.", 500));
    }
}

internal sealed class SupplierEditor : EditDialog
{
    private readonly TextEdit _code = new();
    private readonly TextEdit _name = new();
    private readonly TextEdit _contact = new();
    private readonly CheckEdit _active = new() { Text = "Aktif" };
    public SupplierCommand Command => new(_code.Text.Trim(), _name.Text.Trim(), _contact.Text.Trim(), _active.Checked);
    public SupplierEditor(Supplier? item) : base(item is null ? "Yeni tedarikçi" : "Tedarikçiyi düzenle")
    {
        _code.Text = item?.Code ?? "";
        _code.ReadOnly = item is not null;
        _name.Text = item?.Name ?? "";
        _contact.Text = item?.Contact ?? "";
        _active.Checked = item?.IsActive ?? true;
        _active.Enabled = item is not null;
        Field("Kod *", _code);
        Field("Ad *", _name);
        Field("İletişim", _contact);
        Field("", _active);
        Rule(_code, FieldRule.Text("Tedarikçi kodu zorunludur.", 40));
        Rule(_name, FieldRule.Text("Tedarikçi adı zorunludur.", 160));
    }
}

internal sealed class SuppliersDialog : XtraForm
{
    private readonly InventoryPresenter _presenter;
    private readonly ListGrid _grid = new(compact: true);

    public SuppliersDialog(InventoryPresenter presenter)
    {
        _presenter = presenter;
        Text = "Tedarikçiler";
        Font = new Font("Segoe UI", 11);
        ClientSize = new Size(760, 460);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.White;
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12) };
        foreach (var (text, primary, item) in new (string, bool, Func<Supplier?>)[] { ("Yeni tedarikçi", true, () => null), ("Düzenle", false, () => _grid.Current<Row>()?.Item ?? throw new DomainValidationException("Önce bir tedarikçi seçin.")) })
        {
            var button = new SimpleButton { Text = text, AutoSize = true };
            UiDesign.Button(button, primary);
            button.Click += async (_, _) => await GuardAsync(async () =>
            {
                var selected = item();
                using var editor = new SupplierEditor(selected);
                if (editor.ShowDialog(this) != DialogResult.OK) return;
                await UiOverlay.RunAsync(this, () => selected is null ? _presenter.CreateSupplierAsync(editor.Command) : _presenter.UpdateSupplierAsync(selected.Id, editor.Command));
                await LoadAsync();
            });
            bar.Controls.Add(button);
        }
        Controls.Add(_grid);
        Controls.Add(bar);
        Shown += async (_, _) => await GuardAsync(LoadAsync);
    }

    private async Task GuardAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception exception) { if (!IsDisposed) UiErrors.Show(exception); }
    }

    private async Task LoadAsync()
    {
        var rows = await _presenter.SuppliersAsync();
        if (!IsDisposed) _grid.Bind(rows.Select(x => new Row(x)).ToArray());
    }

    private sealed class Row(Supplier item)
    {
        [Browsable(false)] public Supplier Item => item;
        [Browsable(false)] public int Id => item.Id;
        [DisplayName("Kod")] public string Code => item.Code;
        [DisplayName("Ad")] public string Name => item.Name;
        [DisplayName("İletişim")] public string? Contact => item.Contact;
        [DisplayName("Durum")] public string State => item.IsActive ? "Aktif" : "Pasif";
    }
}
