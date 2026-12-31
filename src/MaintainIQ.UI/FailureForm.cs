using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.Failures;

namespace MaintainIQ.UI;

internal sealed class FailureForm : ModuleForm, IRecordModule
{
    private readonly FailurePresenter _presenter;
    private readonly GridControl _grid = new() { Dock = DockStyle.Fill };
    private readonly GridView _view;
    private readonly GridLayoutFile _layout;
    private bool _layoutLoaded;
    private bool _equipmentLoaded;
    private int? _pending;
    private readonly DateEdit _from = new();
    private readonly DateEdit _to = new();
    private readonly TreeListLookUpEdit _equipment = new();
    private readonly CheckEdit _descendants = new() { Text = "Alt ekipmanlar", Checked = true };
    private readonly ComboBoxEdit _severityFilter = new();
    private readonly ComboBoxEdit _statusFilter = new();

    public FailureForm(FailurePresenter presenter, ICurrentUser user)
    {
        _presenter = presenter;
        Text = "Arızalar";
        Heading.Title = "Arıza yönetimi";
        Heading.Subtitle = "Bildirimden iş emrine, her müdahalenin izini takip edin.";
        _view = ConfigureGrid(_grid);
        _view.OptionsView.RowAutoHeight = true;
        _view.OptionsView.ShowPreview = false;
        var wrappedText = new DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit();
        _grid.RepositoryItems.Add(wrappedText);
        _view.CustomColumnDisplayText += (_, e) =>
        {
            if (e.Column.FieldName == "Severity" && e.Value is FailureSeverity severity) e.DisplayText = UiLabels.Severity(severity);
            if (e.Column.FieldName == "Status" && e.Value is FailureStatus status) e.DisplayText = UiLabels.Failure(status);
            if (e.Column.FieldName == "WorkOrderNumber" && e.Value is null) e.DisplayText = "—";
        };
        _layout = GridLayoutFile.For(_view, GridLayoutFile.PathFor(user.UserAccountId, "failures"));
        Controls.Add(_grid);
        _grid.BringToFront();
        BuildFilters();
        Action("Yenile (F5)", ReloadAsync);
        Action("Arıza bildir", ReportAsync, presenter.CanReport);
        Action("AI ile analiz et", AnalyzeAsync, icon: "overview", primary: true);
        Action("Kabul et", async () =>
        {
            var id = Selected().Id;
            await WithOverlayAsync(() => presenter.AcknowledgeAsync(id));
            await ReloadAsync();
            Notify("Arıza kabul edildi", $"{id} numaralı bildirim incelemeye alındı.");
        }, presenter.CanManage);
        Action("İş emri oluştur", CreateOrderAsync, presenter.CanCreateOrder);
        Action("Çözüldü", ResolveAsync, presenter.CanManage);
        NewRecord = presenter.CanReport ? ReportAsync : null;
        Action("Düzeni kaydet", () => { _layout.Save(); Status.Text = "Kişisel tablo düzeni kaydedildi."; return Task.CompletedTask; });
        Action("Dışa aktar", ExportAsync);
        Action("Fotoğraflar",()=>
        {
            using var gallery=new FailurePhotosDialog(presenter,Selected());
            gallery.ShowDialog(this); return Task.CompletedTask;
        });
        _view.RowStyle += (_, e) =>
        {
            if (e.RowHandle >= 0 && _view.GetRow(e.RowHandle) is FailureGridRow row && row.Item.Severity == FailureSeverity.Critical)
                e.Appearance.ForeColor = Color.Firebrick;
        };
    }

    public async Task ShowRecordAsync(int id)
    {
        _pending = id;
        if (_layoutLoaded) await RefreshAsync();
    }

    private async Task AnalyzeAsync()
    {
        var row = new FailureGridRow(Selected());
        var key = Environment.GetEnvironmentVariable("MAINTAINIQ_LLM_API_KEY");
        if (string.IsNullOrWhiteSpace(key)) key = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
            throw new DomainValidationException("OPENAI_API_KEY ortam değişkenini tanımlayıp uygulamayı yeniden açın.");

        var details = $"Ekipman: {row.EquipmentName}\nCiddiyet: {row.Severity}\nAçıklama: {row.Description}";
        var title = $"AI arıza analizi • #{row.Id}";
        if (XtraMessageBox.Show(this, $"Bu bilgiler analiz için OpenAI'a gönderilsin mi? API ücreti oluşabilir.\n\n{details}",
            title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        Status.Text = "Arıza analiz ediliyor…";
        try
        {
            var result = await FailureAnalysis.AnalyzeAsync(key, details);
            if (!IsDisposed)
                XtraMessageBox.Show(this, $"{row.EquipmentName}\n\n{result}\n\nBu bir ön değerlendirmedir. Uzman doğrulaması gerekir.", title);
        }
        finally
        {
            if (!IsDisposed) Status.Text = "";
        }
    }

    private async Task ResolveAsync()
    {
        var row = Selected();
        if (Confirm($"{row.EquipmentName} arızası çözüldü olarak işaretlensin mi?", "Arızayı kapat"))
            await SaveAsync(() => _presenter.ResolveAsync(row.Id), "Arıza çözüldü", row.EquipmentName);
    }

    private FailureListItemDto Selected() => (_view.GetFocusedRow() as FailureGridRow)?.Item
        ?? throw new DomainValidationException("Önce bir arıza seçin.");

    protected override async Task LoadAsync()
    {
        if (!_equipmentLoaded)
        {
            var tree = await _presenter.EquipmentAsync();
            if (IsDisposed) return;
            _equipment.Properties.DataSource = new[] { new EquipmentTreeItemDto { Id=0, Name="Tüm ekipmanlar" } }.Concat(tree).ToArray();
            _equipmentLoaded = true;
        }
        var filter = new FailureFilter(
            _from.EditValue is DateTime from ? DateOnly.FromDateTime(from) : null,
            _to.EditValue is DateTime to ? DateOnly.FromDateTime(to) : null,
            Convert.ToInt32(_equipment.EditValue) is var equipmentId && equipmentId>0 ? equipmentId : null,
            _descendants.Checked,
            _severityFilter.SelectedIndex>0 ? Enum.GetValues<FailureSeverity>()[_severityFilter.SelectedIndex-1] : null,
            _statusFilter.SelectedIndex>0 ? Enum.GetValues<FailureStatus>()[_statusFilter.SelectedIndex-1] : null);
        var rows = await _presenter.SearchAsync(filter);
        if (IsDisposed) return;
        _grid.DataSource = rows.Select(row => new FailureGridRow(row)).ToArray();
        Empty.Title = filter == new FailureFilter() ? "Arıza listeniz henüz boş" : "Eşleşen kayıt bulunamadı";
        Empty.Description = "Filtreleri temizleyebilir veya “Arıza bildir” ile yeni bir kayıt ekleyebilirsiniz.";
        Empty.Visible = rows.Count == 0;
        Empty.BringToFront();
        Metrics.Set(new("AÇIK BİLDİRİMLER", rows.Count(x => x.Status is FailureStatus.Open or FailureStatus.InReview).ToString(), "İnceleme veya müdahale bekliyor", UiColors.Amber),
            new("KRİTİK ARIZALAR", rows.Count(x => x.Severity == FailureSeverity.Critical && x.Status is FailureStatus.Open or FailureStatus.InReview).ToString(), "Öncelikli değerlendirme gerektirir", UiColors.Red),
            new("ÇÖZÜLEN", rows.Count(x => x.Status == FailureStatus.Resolved).ToString(), "Tamamlanan arıza kayıtları", UiColors.Teal));
        var captions = new Dictionary<string, string>
        {
            ["Id"] = "No", ["EquipmentId"] = "Ekipman no", ["EquipmentName"] = "Ekipman",
            ["CauseName"] = "Neden", ["ReportedBy"] = "Bildiren", ["Severity"] = "Ciddiyet",
            ["Status"] = "Durum", ["Description"] = "Açıklama", ["ReportedAt"] = "Bildirim tarihi",
            ["WorkOrderNumber"] = "İş emri"
        };
        foreach (var pair in captions) _view.Columns[pair.Key].Caption = pair.Value;
        FailureGridExport.ConfigureDate(_view);
        _view.Columns["EquipmentName"].SummaryItem.SummaryType = DevExpress.Data.SummaryItemType.Count;
        _view.Columns["EquipmentName"].SummaryItem.DisplayFormat = "{0} kayıt";
        if (!_layoutLoaded)
        {
            // Give long fields most of the space; initialize once so refreshing
            // does not discard widths or columns the user adjusted during this session.
            foreach (var field in new[] { "EquipmentId", "CauseName", "ReportedBy", "Id" }) _view.Columns[field].Visible = false;
            _view.Columns["EquipmentName"].Width = 250;
            _view.Columns["Description"].Width = 430;
            _view.Columns["WorkOrderNumber"].Width = 280;
            _view.Columns["ReportedAt"].Width = 170;
            _view.Columns["Severity"].Width = 95;
            _view.Columns["Status"].Width = 115;
            _layout.TryRestore();
            _layoutLoaded = true;
        }
        // Older saved layouts disabled auto width, leaving half the grid empty.
        _view.OptionsView.ColumnAutoWidth = true;
        FailureGridExport.ConfigureDate(_view);
        _view.OptionsView.RowAutoHeight = true;
        foreach (var field in new[] { "EquipmentName", "Description", "WorkOrderNumber" })
        {
            _view.Columns[field].ColumnEdit = _grid.RepositoryItems.OfType<DevExpress.XtraEditors.Repository.RepositoryItemMemoEdit>().First();
            _view.Columns[field].AppearanceCell.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
            _view.Columns[field].AppearanceCell.Options.UseTextOptions = true;
        }
        foreach (var (field, minimum) in new[]
        {
            ("EquipmentName", 160), ("Description", 220), ("WorkOrderNumber", 190),
            ("ReportedAt", 145), ("Severity", 80), ("Status", 95)
        })
            _view.Columns[field].MinWidth = LogicalToDeviceUnits(minimum);
        if (_pending is int id)
        {
            _pending = null;
            _view.ActiveFilter.Clear();
            _view.ApplyFindFilter("");
            for (var handle = 0; handle < _view.DataRowCount; handle++)
                if (_view.GetRow(handle) is FailureGridRow match && match.Id == id) { _view.FocusedRowHandle = handle; _view.MakeRowVisible(handle); break; }
        }
        Status.Text = rows.Count == 0 ? "Henüz arıza yok. Arıza bildir ile kayıt oluşturabilirsiniz." : $"{rows.Count} arıza • Sütun filtreleriyle tarih, durum ve ciddiyet seçebilirsiniz.";
    }

    private void BuildFilters()
    {
        var bar = new FlowLayoutPanel { Dock=DockStyle.Top, Height=102, BackColor=Color.White,
            Padding=new Padding(20,6,12,6), WrapContents=false, AutoScroll=true };
        void Field(string caption, Control control, int width)
        {
            var panel=new Panel { Width=width, Height=78, Margin=new Padding(0,0,10,0) };
            panel.Controls.Add(control);
            control.Dock=DockStyle.Top;
            control.Height=32;
            panel.Controls.Add(new Label { Text=caption, Dock=DockStyle.Top, Height=22, ForeColor=UiColors.Muted, Font=new Font("Segoe UI",9) });
            bar.Controls.Add(panel);
        }
        foreach (var date in new[] {_from,_to})
        {
            date.EditValue=null;
            date.Properties.NullText="Tarih seçin";
            date.Properties.AllowNullInput=DevExpress.Utils.DefaultBoolean.True;
            date.Properties.DisplayFormat.FormatString="dd.MM.yyyy";
            date.Properties.DisplayFormat.FormatType=DevExpress.Utils.FormatType.DateTime;
        }
        _equipment.Properties.ValueMember="Id";
        _equipment.Properties.DisplayMember="Name";
        _equipment.Properties.TreeList.KeyFieldName="Id";
        _equipment.Properties.TreeList.ParentFieldName="ParentId";
        _equipment.EditValue=0;
        _equipment.Properties.NullText="Tüm ekipmanlar";
        _severityFilter.Properties.Items.Add("Tüm ciddiyetler");
        _severityFilter.Properties.Items.AddRange(Enum.GetValues<FailureSeverity>().Select(x=>(object)UiLabels.Severity(x)).ToArray());
        _statusFilter.Properties.Items.Add("Tüm durumlar");
        _statusFilter.Properties.Items.AddRange(Enum.GetValues<FailureStatus>().Select(x=>(object)UiLabels.Failure(x)).ToArray());
        foreach (var combo in new[] {_severityFilter,_statusFilter}) { combo.SelectedIndex=0; combo.Properties.TextEditStyle=DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor; }
        Field("Başlangıç",_from,112);
        Field("Bitiş",_to,112);
        Field("Ekipman kapsamı",_equipment,190);
        var equipmentPanel=(Panel)_equipment.Parent!;
        _descendants.Dock=DockStyle.Bottom;
        _descendants.Height=20;
        equipmentPanel.Controls.Add(_descendants);
        Field("Ciddiyet",_severityFilter,110);
        Field("Durum",_statusFilter,120);
        var apply=new SimpleButton {Text="Uygula", Width=88, Margin=new Padding(0,22,8,0)};
        var clear=new SimpleButton {Text="Temizle",Width=88,Margin=new Padding(0,22,0,0)};
        UiDesign.Button(apply,true); UiDesign.Button(clear);
        apply.Click+=async (_,_)=>await ExecuteAsync(ReloadAsync);
        clear.Click+=async (_,_)=>await ExecuteAsync(async ()=>
        {
            _from.EditValue=_to.EditValue=null; _equipment.EditValue=0;
            _severityFilter.SelectedIndex=_statusFilter.SelectedIndex=0; _descendants.Checked=true;
            await ReloadAsync();
        });
        bar.Controls.Add(apply); bar.Controls.Add(clear);
        Controls.Add(bar);
        // Dock ordering: heading, metrics, actions, filters, then the result area.
        Controls.SetChildIndex(bar,Controls.GetChildIndex(Toolbar));
        _grid.BringToFront();
    }

    private async Task ReportAsync()
    {
        var equipment = await _presenter.EquipmentAsync();
        var causes = await _presenter.CausesAsync();
        using var dialog = new FailureEditor(equipment, causes);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var id=0;
        await WithOverlayAsync(async () => id=await _presenter.ReportAsync(dialog.EquipmentId, dialog.CauseId, dialog.Severity, dialog.DescriptionText));
        if(dialog.PhotoPath is { } path)
        {
            try {await WithOverlayAsync(() => _presenter.UploadPhotoAsync(id,path));}
            catch(Exception exception)
            {
                UiErrors.Log(exception);
                XtraMessageBox.Show(this,"Arıza kaydedildi, ancak fotoğraf eklenemedi. Kaydı seçip Fotoğraflar bölümünden yeniden deneyebilirsiniz.","Fotoğraf yüklenemedi");
            }
        }
        await ReloadAsync();
        Notify("Arıza bildirildi", $"Kayıt no: {id}");
    }

    private async Task CreateOrderAsync()
    {
        var row = Selected();
        if (row.WorkOrderNumber is not null)
            throw new DomainValidationException($"Bu arızaya bağlı iş emri zaten var: {row.WorkOrderNumber}");
        if (XtraMessageBox.Show(this, $"{row.Id} numaralı arızadan iş emri oluşturulsun mu?", "İş emri",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var id = 0;
        await WithOverlayAsync(async () => id = await _presenter.CreateOrderAsync(row.Id));
        await ReloadAsync();
        Status.Text = $"İş emri oluşturuldu • kayıt no: {id}";
        Notify("İş emri oluşturuldu", $"{row.EquipmentName} • kayıt no: {id}");
    }

    private Task ExportAsync()
    {
        if (GridExport.Prompt(this, "MaintainIQ-Arizalar", _grid, "Arızalar")) Status.Text = "Tablo dışa aktarıldı.";
        return Task.CompletedTask;
    }
}

internal sealed class FailureEditor : EditDialog
{
    private readonly TreeListLookUpEdit _equipment = new();
    private readonly LookUpEdit _cause = new();
    private readonly ComboBoxEdit _severity = new();
    private readonly MemoEdit _description = new();
    public int EquipmentId => Convert.ToInt32(_equipment.EditValue);
    public int CauseId => Convert.ToInt32(_cause.EditValue);
    public FailureSeverity Severity => ((SeverityOption)_severity.SelectedItem).Value;
    public string DescriptionText => _description.Text.Trim();
    public string? PhotoPath {get;private set;}
    public FailureEditor(IReadOnlyList<EquipmentTreeItemDto> equipment, IReadOnlyList<FailureCauseOption> causes) : base("Yeni arıza bildirimi")
    {
        ClientSize = new Size(640, 500);
        _equipment.Properties.DataSource = equipment;
        _equipment.Properties.ValueMember = "Id";
        _equipment.Properties.DisplayMember = "Name";
        _equipment.Properties.TreeList.KeyFieldName = "Id";
        _equipment.Properties.TreeList.ParentFieldName = "ParentId";
        _equipment.Properties.NullText = "Ekipman seçin";
        _cause.Properties.DataSource = causes;
        _cause.Properties.ValueMember = "Id";
        _cause.Properties.DisplayMember = "Name";
        _cause.Properties.NullText = "Neden seçin";
        _severity.Properties.Items.AddRange(Enum.GetValues<FailureSeverity>().Select(x => (object)new SeverityOption(x)).ToArray());
        _severity.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        _severity.SelectedIndex = 1;
        Field("Ekipman *", _equipment);
        Field("Neden *", _cause);
        Field("Ciddiyet *", _severity);
        Field("Açıklama *", _description);
        var choosePhoto=new SimpleButton {Text="Fotoğraf seç (isteğe bağlı)"};
        UiDesign.Button(choosePhoto);
        choosePhoto.Click+=(_,_)=>
        {
            using var dialog=new OpenFileDialog {Filter="Fotoğraflar|*.jpg;*.jpeg;*.png",Multiselect=false};
            if(dialog.ShowDialog(this)!=DialogResult.OK) return;
            PhotoPath=dialog.FileName;
            choosePhoto.Text=Path.GetFileName(PhotoPath);
        };
        Field("Fotoğraf",choosePhoto);
        Rule(_equipment, FieldRule.Selected("Ekipman seçin."));
        Rule(_cause, FieldRule.Selected("Neden seçin."));
        Rule(_description, FieldRule.Text("Açıklama zorunludur.", 2000));
    }
    private sealed record SeverityOption(FailureSeverity Value)
    {
        public override string ToString() => UiLabels.Severity(Value);
    }
}
