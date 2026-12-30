using DevExpress.XtraEditors;
using DevExpress.XtraTreeList;
using MaintainIQ.Data.ReadModels;

namespace MaintainIQ.UI;

internal sealed class EquipmentForm : ModuleForm
{
    private readonly EquipmentPresenter _presenter;
    private readonly TreeList _tree = new() { Dock = DockStyle.Fill, KeyFieldName = "Id", ParentFieldName = "ParentId" };
    private IReadOnlyList<EquipmentTreeItemDto> _items = [];
    private readonly EquipmentDetailPanel _detail;
    private readonly EquipmentCards _cards;

    public EquipmentForm(EquipmentPresenter presenter)
    {
        _presenter = presenter;
        _detail = new EquipmentDetailPanel(presenter);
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
        _tree.CustomColumnDisplayText += (_, e) =>
        {
            if (e.Column.FieldName == "Status" && e.Value is MaintainIQ.Domain.Enums.EquipmentStatus status)
                e.DisplayText = UiLabels.Equipment(status);
        };
        Action("Yenile (F5)", ReloadAsync);
        Action("Kart / ağaç", () =>
        {
            _cards.Visible=!_cards.Visible; _tree.Visible=!_cards.Visible;
            split.Panel2Collapsed=_cards.Visible;
            if (_cards.Visible) _cards.BringToFront(); else _tree.BringToFront();
            return Task.CompletedTask;
        });
        Action("Yeni ekipman", () => EditAsync(null), presenter.CanEdit);
        Action("Düzenle", () => EditAsync(Selected()), presenter.CanEdit);
        Action("Taşı", MoveAsync, presenter.CanEdit);
        Action("Sil", DeleteAsync, presenter.CanEdit);
        var expanded=true;
        Action("Aç / daralt", () =>
        {
            if (expanded) _tree.CollapseAll(); else _tree.ExpandAll();
            expanded=!expanded;
            return Task.CompletedTask;
        });
    }

    private EquipmentTreeItemDto Selected() => _tree.GetDataRecordByNode(_tree.FocusedNode) as EquipmentTreeItemDto
        ?? throw new MaintainIQ.Domain.Common.DomainValidationException("Önce bir ekipman seçin.");

    protected override async Task ReloadAsync()
    {
        var selectedId = (_tree.GetDataRecordByNode(_tree.FocusedNode) as EquipmentTreeItemDto)?.Id;
        var rows = await _presenter.LoadAsync();
        if (IsDisposed) return;
        _items = rows;
        _cards.SetItems(rows);
        Empty.Title = "Envanteriniz için ilk adım";
        Empty.Description = "Tesisinizi, üretim hatlarını ve makinelerinizi ekleyin.\nBaşlamak için “Yeni ekipman” düğmesini kullanın.";
        Empty.Visible = rows.Count == 0;
        Empty.BringToFront();
        Metrics.Set(new("TOPLAM EKİPMAN", rows.Count.ToString(), "Tesis envanterindeki varlıklar", UiColors.Teal),
            new("ÇALIŞIR DURUMDA", rows.Count(x => x.Status == MaintainIQ.Domain.Enums.EquipmentStatus.Operational).ToString(), "Operasyona hazır ekipmanlar", UiColors.Teal),
            new("ARIZALI", rows.Count(x => x.Status == MaintainIQ.Domain.Enums.EquipmentStatus.Faulty).ToString(), "Müdahale bekleyen ekipmanlar", UiColors.Red));
        _tree.DataSource = rows;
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
        _tree.ExpandAll();
        if (selectedId is int id) _tree.FocusedNode = _tree.FindNodeByKeyID(id);
        Status.Text = rows.Count == 0 ? "Henüz ekipman yok. Yeni ekipman ile başlayın." : $"{rows.Count} ekipman";
    }

    private async Task EditAsync(EquipmentTreeItemDto? selected)
    {
        using var dialog = new EquipmentEditor(selected, _items);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (selected is null) await _presenter.CreateAsync(dialog.Code, dialog.EquipmentName, dialog.LocationText, dialog.ParentId);
        else await _presenter.UpdateAsync(selected.Id, dialog.EquipmentName, dialog.LocationText);
        await ReloadAsync();
    }

    private async Task MoveAsync()
    {
        var selected = Selected();
        using var dialog = new ParentEditor(_items.Where(x => x.Id != selected.Id).ToArray(), selected.ParentId);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await _presenter.MoveAsync(selected.Id, dialog.ParentId);
        await ReloadAsync();
    }

    private async Task DeleteAsync()
    {
        var selected = Selected();
        if (XtraMessageBox.Show(this, $"{selected.Code} — {selected.Name} ekipmanı silinsin mi?",
            "Ekipmanı sil", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        await _presenter.DeleteAsync(selected.Id);
        await ReloadAsync();
    }
}

internal class EditDialog : XtraForm
{
    private readonly TableLayoutPanel _layout = new() { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(24), ColumnCount = 2 };
    private readonly FlowLayoutPanel _buttons = new() { Dock = DockStyle.Bottom, Height = 56, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
    protected readonly SimpleButton Save = new() { Text = "Kaydet", Width = 110, Height = 34 };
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
    protected void Finish(Func<bool> validate)
    {
        Save.Click += (_, _) => { if (validate()) { DialogResult = DialogResult.OK; Close(); } };
    }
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
        Finish(() =>
        {
            foreach (var field in new[] { _code, _name, _location })
            {
                field.ErrorText = string.IsNullOrWhiteSpace(field.Text) ? "Bu alan zorunludur." : "";
                if (field.ErrorText.Length > 0) { field.Focus(); return false; }
            }
            return true;
        });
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
        Finish(() => true);
    }
}
