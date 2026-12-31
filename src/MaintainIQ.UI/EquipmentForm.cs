using DevExpress.XtraEditors;
using DevExpress.XtraEditors.DXErrorProvider;
using DevExpress.XtraTreeList;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Security;

namespace MaintainIQ.UI;

internal sealed class EquipmentForm : ModuleForm, IRecordModule
{
    private readonly EquipmentPresenter _presenter;
    private readonly TreeList _tree = new() { Dock = DockStyle.Fill, KeyFieldName = "Id", ParentFieldName = "ParentId" };
    private IReadOnlyList<EquipmentTreeItemDto> _items = [];
    private readonly EquipmentDetailPanel _detail;
    private readonly EquipmentCards _cards;
    private readonly GridLayoutFile _layout;
    private bool _columnsReady;
    private int? _pending;

    public EquipmentForm(EquipmentPresenter presenter, ICurrentUser user)
    {
        _presenter = presenter;
        _detail = new EquipmentDetailPanel(presenter);
        _layout = GridLayoutFile.For(_tree, GridLayoutFile.PathFor(user.UserAccountId, "equipment"));
        Text = "Ekipman";
        Heading.Title = "Ekipman envanteri";
        Heading.Subtitle = "Tesis yapısını düzenleyin, varlıklarınızı tek bir yerde takip edin.";
        _tree.Appearance.Row.Font = new Font("Segoe UI", 10);
        _tree.Appearance.HeaderPanel.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        _tree.Appearance.HeaderPanel.ForeColor = UiColors.Muted;
        _tree.RowHeight = 38;
        _tree.OptionsBehavior.Editable = false;
        _tree.OptionsView.ShowAutoFilterRow = true;
        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new Size(900, 400), SplitterDistance = 510, Panel1MinSize = 220, Panel2MinSize = 280, BackColor = UiColors.Line, SplitterWidth = 8 };
        _cards = new EquipmentCards(id =>
        {
            _cards!.Visible=false; _tree.Visible=true; split.Panel2Collapsed=false;
            _tree.BringToFront(); _tree.FocusedNode=_tree.FindNodeByKeyID(id);
        }) {Visible=false};
        split.Panel1.Controls.Add(_tree);
        split.Panel1.Controls.Add(_cards);
        split.Panel2.Controls.Add(_detail);
        Controls.Add(split);
        split.BringToFront();
        _tree.FocusedNodeChanged += async (_, _) =>
        {
            if (_tree.GetDataRecordByNode(_tree.FocusedNode) is EquipmentTreeItemDto row)
                await _detail.ShowEquipmentAsync(row);
        };
        ShowStatusText(_tree);
        // Bırakma TreeList'e uygulanmaz; onaydan sonra servis taşır ve ağaç veritabanından yenilenir.
        _tree.OptionsDragAndDrop.DragNodesMode = presenter.CanEdit ? DragNodesMode.Single : DragNodesMode.None;
        _tree.OptionsDragAndDrop.DropNodesMode = DropNodesMode.Standard;
        _tree.BeforeDropNode += (_, e) =>
        {
            e.Cancel = true;
            if (_tree.GetDataRecordByNode(e.SourceNode) is not EquipmentTreeItemDto source) return;
            var target = e.DestinationNode is null ? null : _tree.GetDataRecordByNode(e.DestinationNode) as EquipmentTreeItemDto;
            if (e.DestinationNode is not null && target is null) return;
            BeginInvoke(async () => await ExecuteAsync(() => DropAsync(source, target)));
        };
        Action("Yenile (F5)", ReloadAsync);
        Action("Kart / ağaç", () =>
        {
            _cards.Visible=!_cards.Visible; _tree.Visible=!_cards.Visible;
            split.Panel2Collapsed=_cards.Visible;
            if (_cards.Visible) _cards.BringToFront(); else _tree.BringToFront();
            LoadCardPhotos();
            return Task.CompletedTask;
        });
        Action("Yeni ekipman", () => EditAsync(null), presenter.CanEdit);
        Action("Düzenle", () => EditAsync(Selected()), presenter.CanEdit);
        Action("Taşı", MoveAsync, presenter.CanEdit);
        Action("Durum ve garanti", ProfileAsync, presenter.CanEdit, "admin");
        Action("Sil", DeleteAsync, presenter.CanEdit);
        Action("Düzeni kaydet", () => { _layout.Save(); Status.Text = "Kişisel tablo düzeni kaydedildi."; return Task.CompletedTask; });
        Action("Dışa aktar", () =>
        {
            if (GridExport.Prompt(this, "MaintainIQ-Ekipman", _tree, "Ekipman")) Status.Text = "Tablo dışa aktarıldı.";
            return Task.CompletedTask;
        });
        var expanded=true;
        Action("Aç / daralt", () =>
        {
            if (expanded) _tree.CollapseAll(); else _tree.ExpandAll();
            expanded=!expanded;
            return Task.CompletedTask;
        });
        NewRecord = presenter.CanEdit ? () => EditAsync(null) : null;
    }

    public async Task ShowRecordAsync(int id)
    {
        _pending = id;
        if (_columnsReady) await RefreshAsync();
    }

    internal static void ShowStatusText(TreeList tree) => tree.CustomColumnDisplayText += (_, e) =>
    {
        if (e.Column.FieldName == "Status" && e.Value is MaintainIQ.Domain.Enums.EquipmentStatus status)
            e.DisplayText = UiLabels.Equipment(status);
    };

    private EquipmentTreeItemDto Selected() => _tree.GetDataRecordByNode(_tree.FocusedNode) as EquipmentTreeItemDto
        ?? throw new MaintainIQ.Domain.Common.DomainValidationException("Önce bir ekipman seçin.");

    protected override async Task LoadAsync()
    {
        var selectedId = _pending ?? (_tree.GetDataRecordByNode(_tree.FocusedNode) as EquipmentTreeItemDto)?.Id;
        var rows = await _presenter.LoadAsync();
        var maintenance = await _presenter.NextMaintenanceAsync();
        if (IsDisposed) return;
        _items = rows;
        _cards.SetItems(rows, maintenance);
        LoadCardPhotos();
        Empty.Title = "Envanteriniz için ilk adım";
        Empty.Description = "Tesisinizi, üretim hatlarını ve makinelerinizi ekleyin.\nBaşlamak için “Yeni ekipman” düğmesini kullanın.";
        Empty.Visible = rows.Count == 0;
        Empty.BringToFront();
        Metrics.Set(new("TOPLAM EKİPMAN", rows.Count.ToString(), "Tesis envanterindeki varlıklar", UiColors.Teal),
            new("ÇALIŞIR DURUMDA", rows.Count(x => x.Status == MaintainIQ.Domain.Enums.EquipmentStatus.Operational).ToString(), "Operasyona hazır ekipmanlar", UiColors.Teal),
            new("ARIZALI", rows.Count(x => x.Status == MaintainIQ.Domain.Enums.EquipmentStatus.Faulty).ToString(), "Müdahale bekleyen ekipmanlar", UiColors.Red));
        _tree.DataSource = rows;
        if (!_columnsReady) ConfigureColumns();
        _tree.ExpandAll();
        if (_pending is not null) { _tree.ActiveFilter.Clear(); _tree.ApplyFindFilter(""); }
        _pending = null;
        if (selectedId is int id) _tree.FocusedNode = _tree.FindNodeByKeyID(id);
        Status.Text = rows.Count == 0 ? "Henüz ekipman yok. Yeni ekipman ile başlayın." : $"{rows.Count} ekipman";
    }

    // Yalnızca ilk yüklemede çalışır; yenileme kullanıcının sütun ayarlarını sıfırlamaz.
    private void ConfigureColumns()
    {
        _tree.PopulateColumns();
        foreach (var field in new[] { "Id", "ParentId", "Level" })
            if (_tree.Columns[field] is { } column) column.Visible = false;
        _tree.Columns["Code"].Caption = "Kod";
        _tree.Columns["Name"].Caption = "Ekipman";
        _tree.Columns["Location"].Caption = "Konum";
        _tree.Columns["Status"].Caption = "Durum";
        _tree.Columns["Path"].Caption = "Ekipman yolu";
        _tree.Columns["Path"].Visible = false;
        _tree.Columns["Location"].Visible = false;
        _tree.Columns["Code"].Width = 130;
        _tree.Columns["Name"].Width = 230;
        _tree.Columns["Status"].Width = 140;
        _tree.Columns["Status"].AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Near;
        _layout.TryRestore();
        _columnsReady = true;
    }

    // Kartlar fotoğrafları beklemeden açılır; bir fotoğrafın hatası envanteri kullanmayı engellemez.
    private async void LoadCardPhotos()
    {
        if (!_cards.Visible) return;
        try { await _cards.LoadPhotosAsync(_presenter.CoverPhotoAsync); }
        catch (Exception exception)
        {
            UiErrors.Log(exception);
            if (!IsDisposed) Status.Text = "Bazı ekipman fotoğrafları yüklenemedi.";
        }
    }

    private async Task DropAsync(EquipmentTreeItemDto source, EquipmentTreeItemDto? target)
    {
        if (source.ParentId == target?.Id) return;
        if (!EquipmentHierarchy.IsAllowedParent(_items, source.Id, target?.Id))
            throw new MaintainIQ.Domain.Common.DomainValidationException("Ekipman kendisine veya bir alt ekipmanına taşınamaz.");
        var destination = target is null ? "kök düzeye" : $"“{target.Name}” altına";
        if (XtraMessageBox.Show(this, $"{source.Code} — {source.Name}, {destination} taşınsın mı?",
            "Ekipmanı taşı", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        await MoveToAsync(source, target?.Id);
    }

    private async Task MoveToAsync(EquipmentTreeItemDto source, int? parentId)
    {
        await WithOverlayAsync(() => _presenter.MoveAsync(source.Id, parentId));
        await ReloadAsync();
        Notify("Ekipman taşındı", $"{source.Code} — {source.Name}");
    }

    private async Task EditAsync(EquipmentTreeItemDto? selected)
    {
        using var dialog = new EquipmentEditor(selected, _items);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await WithOverlayAsync(() => selected is null
            ? _presenter.CreateAsync(dialog.Code, dialog.EquipmentName, dialog.LocationText, dialog.ParentId)
            : _presenter.UpdateAsync(selected.Id, dialog.EquipmentName, dialog.LocationText));
        await ReloadAsync();
        Notify(selected is null ? "Ekipman eklendi" : "Ekipman güncellendi", dialog.EquipmentName);
    }

    private async Task MoveAsync()
    {
        var selected = Selected();
        using var dialog = new ParentEditor(_items.Where(x => EquipmentHierarchy.IsAllowedParent(_items, selected.Id, x.Id)).ToArray(), selected.ParentId);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (dialog.ParentId != selected.ParentId) await MoveToAsync(selected, dialog.ParentId);
    }

    private async Task ProfileAsync()
    {
        var selected = Selected();
        var current = await _presenter.ProfileAsync(selected) ?? throw new MaintainIQ.Domain.Common.DomainValidationException("Ekipman artık bulunamıyor; listeyi yenileyin.");
        using var dialog = new EquipmentProfileEditor(current);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await SaveAsync(() => _presenter.SaveProfileAsync(current, dialog.Status, dialog.IsCritical, dialog.Warranty), "Ekipman güncellendi", $"{selected.Code} — {selected.Name}");
    }

    private async Task DeleteAsync()
    {
        var selected = Selected();
        if (XtraMessageBox.Show(this, $"{selected.Code} — {selected.Name} ekipmanı silinsin mi?",
            "Ekipmanı sil", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        await WithOverlayAsync(() => _presenter.DeleteAsync(selected.Id));
        await ReloadAsync();
        Notify("Ekipman silindi", $"{selected.Code} — {selected.Name}");
    }
}

internal class EditDialog : XtraForm
{
    private readonly TableLayoutPanel _layout = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(24), ColumnCount = 2 };
    private readonly FlowLayoutPanel _buttons = new() { Dock = DockStyle.Bottom, Height = 56, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
    protected readonly SimpleButton Save = new() { Text = "Kaydet", Width = 110, Height = 34 };
    internal DXValidationProvider Validation { get; } = new() { ValidationMode = ValidationMode.Manual };
    protected EditDialog(string title)
    {
        Text = title;
        ClientSize = new Size(600, 380);
        MinimumSize = new Size(540, 360);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 11);
        BackColor = UiColors.Canvas;
        UiDesign.Button(Save, true);
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72));
        Controls.Add(_layout);
        Controls.Add(_buttons);
        _buttons.Controls.Add(Save);
        var cancel = new SimpleButton { Text = "İptal", DialogResult = DialogResult.Cancel, Width = 100, Height = 34 };
        _buttons.Controls.Add(cancel);
        CancelButton = cancel;
        AcceptButton = Save;
        Save.Click += (_, _) => { if (Validation.ValidateAndFocus()) { DialogResult = DialogResult.OK; Close(); } };
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) Validation.Dispose();
        base.Dispose(disposing);
    }
    protected void Field(string name, Control control)
    {
        var row = _layout.RowCount++;
        _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, control is MemoEdit ? 110 : 48));
        _layout.Controls.Add(new LabelControl { Text = name, Dock = DockStyle.Fill }, 0, row);
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(3, 8, 3, 8);
        _layout.Controls.Add(control, 1, row);
    }
    protected void Rule(BaseEdit field, FieldRule rule) => Validation.SetValidationRule(field, rule);
    internal static LookUpEdit Parents(IReadOnlyList<EquipmentTreeItemDto> items, int? selected)
    {
        var lookup = new LookUpEdit();
        lookup.Properties.DataSource = new[] { new ParentOption(0, "— Kök ekipman —") }
            .Concat(items.Select(x => new ParentOption(x.Id, $"{x.Code} • {x.Name}"))).ToArray();
        lookup.Properties.ValueMember = "Id";
        lookup.Properties.DisplayMember = "Name";
        lookup.EditValue = selected ?? 0;
        return lookup;
    }
    private sealed record ParentOption(int Id, string Name);
}

internal sealed class EquipmentEditor : EditDialog
{
    private readonly TextEdit _code = new();
    private readonly TextEdit _name = new();
    private readonly TextEdit _location = new();
    private readonly LookUpEdit _parent;
    public string Code => _code.Text.Trim();
    public string EquipmentName => _name.Text.Trim();
    public string LocationText => _location.Text.Trim();
    public int? ParentId => Convert.ToInt32(_parent.EditValue) is var id && id > 0 ? id : null;
    public EquipmentEditor(EquipmentTreeItemDto? item, IReadOnlyList<EquipmentTreeItemDto> items) : base(item is null ? "Yeni ekipman" : "Ekipmanı düzenle")
    {
        _code.Text = item?.Code ?? "";
        _code.ReadOnly = item is not null;
        _name.Text = item?.Name ?? "";
        _location.Text = item?.Location ?? "";
        _parent = Parents(items, item?.ParentId);
        _parent.Enabled = item is null;
        Field("Kod *", _code);
        Field("Ad *", _name);
        Field("Konum *", _location);
        Field("Üst ekipman", _parent);
        Rule(_code, FieldRule.Text("Ekipman kodu zorunludur.", 50));
        Rule(_name, FieldRule.Text("Ekipman adı zorunludur.", 160));
        Rule(_location, FieldRule.Text("Konum zorunludur.", 200));
    }
}

internal sealed class EquipmentProfileEditor : EditDialog
{
    private readonly ComboBoxEdit _status = UiEditors.Combo(Enum.GetValues<MaintainIQ.Domain.Enums.EquipmentStatus>()
        .Select(x => new Option<MaintainIQ.Domain.Enums.EquipmentStatus>(x, UiLabels.Equipment(x))));
    private readonly CheckEdit _critical = new() { Text = "Kritik ekipman" };
    private readonly DateEdit _warranty = FilterBar.Date(DateTime.Today);
    public MaintainIQ.Domain.Enums.EquipmentStatus Status => _status.Value<MaintainIQ.Domain.Enums.EquipmentStatus>();
    public bool IsCritical => _critical.Checked;
    public DateOnly? Warranty => _warranty.EditValue is DateTime date ? DateOnly.FromDateTime(date) : null;
    public EquipmentProfileEditor(MaintainIQ.Domain.Entities.Equipment item) : base($"{item.Code} • Durum ve garanti")
    {
        _status.Choose(item.Status);
        _critical.Checked = item.IsCritical;
        _warranty.Properties.AllowNullInput = DevExpress.Utils.DefaultBoolean.True;
        _warranty.Properties.NullText = "Belirtilmedi";
        _warranty.EditValue = item.WarrantyEndDate?.ToDateTime(TimeOnly.MinValue);
        Field("Durum *", _status);
        Field("Önem", _critical);
        Field("Garanti bitişi", _warranty);
    }
}

internal sealed class ParentEditor : EditDialog
{
    private readonly LookUpEdit _parent;
    public int? ParentId => Convert.ToInt32(_parent.EditValue) is var id && id > 0 ? id : null;
    public ParentEditor(IReadOnlyList<EquipmentTreeItemDto> items, int? selected) : base("Ekipmanı taşı")
    {
        _parent = Parents(items, selected);
        Field("Yeni üst ekipman", _parent);
    }
}
