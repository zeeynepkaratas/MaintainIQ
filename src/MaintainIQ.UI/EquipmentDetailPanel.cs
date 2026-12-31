using DevExpress.XtraEditors;
using DevExpress.XtraTab;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Services.Qr;
using System.Drawing.Printing;

namespace MaintainIQ.UI;

internal sealed class EquipmentDetailPanel : UserControl
{
    private readonly EquipmentPresenter _presenter;
    private readonly Label _name = new() { Dock = DockStyle.Top, Height = 62, Padding = new Padding(20, 14, 16, 0), Font = new Font("Segoe UI", 17, FontStyle.Bold), ForeColor = UiColors.Ink };
    private readonly Label _state = new() { Dock = DockStyle.Top, Height = 34, Padding = new Padding(20, 0, 12, 0), Font = new Font("Segoe UI", 10), ForeColor = UiColors.Teal };
    private readonly Label _facts = new() { Dock = DockStyle.Top, Height = 146, Padding = new Padding(10, 7, 10, 4), Font = new Font("Segoe UI", 9), AutoEllipsis = true, ForeColor = UiColors.Muted };
    private readonly PictureBox _qr = new() { SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Top, Height = 160, BackColor = Color.White };
    private readonly GridControl _failures = new() { Dock = DockStyle.Fill };
    private readonly GridControl _plans = new() { Dock = DockStyle.Fill };
    private readonly GridControl _orders = new() { Dock = DockStyle.Fill };
    private readonly GridControl _cost = new() { Dock = DockStyle.Fill };
    private readonly Label _costPeriod = new() { Dock = DockStyle.Top, Height = 52, Padding = new Padding(14, 8, 14, 0), Font = new Font("Segoe UI", 9), ForeColor = UiColors.Muted };
    private readonly XtraTabPage _costPage = new() { Text = "Maliyet" };
    private readonly XtraTabControl _tabs = new() { Dock = DockStyle.Fill };
    private int? _costLoadedFor;
    private readonly FlowLayoutPanel _photos = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(14), BackColor = Color.White };
    private readonly SimpleButton _upload = new() { Text = "Fotoğraf ekle", Dock = DockStyle.Bottom, Height = 42 };
    private readonly Label _loading = new() { Dock = DockStyle.Bottom, Height = 28, Padding = new Padding(16, 0, 0, 0), ForeColor = UiColors.Muted };
    private EquipmentTreeItemDto? _selected;
    private QrLabel? _label;
    private int _version;
    private readonly ToolTip _tips = new();

    public EquipmentDetailPanel(EquipmentPresenter presenter)
    {
        _presenter = presenter;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        _name.Text = "Ekipman detayları";
        _state.Text = "Ağaçtan bir ekipman seçin";
        _tabs.AppearancePage.Header.Font = new Font("Segoe UI", 9);
        var general = new XtraTabPage { Text = "Genel", AutoScroll = true };
        var failure = new XtraTabPage { Text = "Arızalar" };
        var plan = new XtraTabPage { Text = "Bakım" };
        var photos = new XtraTabPage { Text = "Fotoğraflar" };
        var orders = new XtraTabPage { Text = "İş emirleri" };
        var qrActions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(12, 3, 0, 0) };
        var save = new SimpleButton { Text = "QR kaydet", AutoSize = true };
        var print = new SimpleButton { Text = "Etiket önizle", AutoSize = true };
        UiDesign.Button(save);
        UiDesign.Button(print);
        save.Click += async (_, _) =>
        {
            if (_label is not { } label) return;
            using var dialog = new SaveFileDialog { Filter = "PNG görsel|*.png", FileName = $"QR-{label.EquipmentCode}.png" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try { await File.WriteAllBytesAsync(dialog.FileName, label.QrPng); }
            catch (Exception exception) { UiErrors.Show(exception); }
        };
        print.Click += (_, _) => { try { PreviewLabel(); } catch (Exception exception) { UiErrors.Show(exception); } };
        qrActions.Controls.Add(save);
        qrActions.Controls.Add(print);
        general.Controls.Add(qrActions);
        var summary = new TableLayoutPanel { Dock = DockStyle.Top, Height = 120, ColumnCount = 2, RowCount = 1, BackColor = Color.White };
        summary.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        _facts.Dock = DockStyle.Fill;
        _qr.Dock = DockStyle.Fill;
        _qr.Padding = new Padding(8);
        summary.Controls.Add(_facts, 0, 0);
        summary.Controls.Add(_qr, 1, 0);
        general.Controls.Add(summary);
        Configure(_failures);
        Configure(_plans);
        Configure(_orders);
        Configure(_cost);
        orders.Controls.Add(_orders);
        _costPage.Controls.Add(_cost);
        _costPage.Controls.Add(_costPeriod);
        failure.Controls.Add(_failures);
        plan.Controls.Add(_plans);
        photos.Controls.Add(_photos);
        photos.Controls.Add(_upload);
        UiDesign.Button(_upload, true);
        _upload.Visible = presenter.CanEdit;
        _upload.Enabled = false;
        _upload.Click += async (_, _) => await UploadAsync();
        _tabs.TabPages.AddRange([general, failure, orders, plan]);
        if (presenter.CanViewCost) _tabs.TabPages.Add(_costPage);
        _tabs.TabPages.Add(photos);
        // Maliyet sorgusu yalnızca sekme açıldığında çalışır.
        _tabs.SelectedPageChanged += async (_, _) => await LoadCostAsync();
        Controls.Add(_tabs);
        Controls.Add(_state);
        Controls.Add(_name);
        Controls.Add(_loading);
    }

    private static void Configure(GridControl grid)
    {
        var view = new GridView(grid);
        view.OptionsBehavior.Editable = false;
        view.OptionsView.ShowGroupPanel = false;
        grid.MainView = view;
        UiDesign.Grid(view);
    }

    public async Task ShowEquipmentAsync(EquipmentTreeItemDto row)
    {
        var version = ++_version;
        _selected = row;
        _label = null;
        _upload.Enabled = false;
        _name.Text = row.Name;
        _state.Text = $"{row.Code}  •  {UiLabels.Equipment(row.Status)}";
        _state.ForeColor = row.Status == MaintainIQ.Domain.Enums.EquipmentStatus.Faulty ? UiColors.Red : UiColors.Teal;
        _facts.Text = $"KONUM\n{row.Location}\n\nEKİPMAN YOLU\n{row.Path}";
        _tips.SetToolTip(_facts, $"{row.Location}\n{row.Path}");
        _loading.Text = "Detaylar yükleniyor…";
        _qr.Image?.Dispose();
        _qr.Image = null;
        ClearPhotos();
        _failures.DataSource = null;
        _plans.DataSource = null;
        _orders.DataSource = null;
        _cost.DataSource = null;
        _costPeriod.Text = "";
        _costLoadedFor = null;
        try
        {
            var qr = _presenter.QrAsync(row.Id);
            var failures = _presenter.FailuresAsync(row.Id);
            var plans = _presenter.PlansAsync(row.Id);
            var photos = _presenter.PhotosAsync(row.Id);
            var orders = _presenter.WorkOrdersAsync(row.Id);
            await Task.WhenAll(qr, failures, plans, photos, orders);
            if (IsDisposed || version != _version) return;
            _label = await qr;
            using (var stream = new MemoryStream(_label.QrPng))
            using (var image = Image.FromStream(stream)) _qr.Image = new Bitmap(image);
            _failures.DataSource = (await failures).Select(x => new { Tarih = x.ReportedAt.LocalDateTime, Ciddiyet = UiLabels.Severity(x.Severity), Durum = UiLabels.Failure(x.Status), Açıklama = x.Description }).ToArray();
            _plans.DataSource = (await plans).Select(x => new { Plan = x.Name, Periyot = $"{x.PeriodValue} {UiLabels.Period(x.PeriodUnit)}", Vade = x.NextDueDate.ToString("dd.MM.yyyy") }).ToArray();
            _orders.DataSource = (await orders).Select(x => new { No = x.Number, Durum = UiLabels.WorkOrder(x.Status), Öncelik = UiLabels.Priority(x.Priority), Oluşturma = x.CreatedAt.LocalDateTime }).ToArray();
            var attachments = await photos;
            if (attachments.Count == 0) _photos.Controls.Add(new Label { Text = "Henüz fotoğraf eklenmedi.\nJPG veya PNG • En fazla 5 MB", AutoSize = true, ForeColor = UiColors.Muted, Padding = new Padding(8) });
            foreach (var attachment in attachments)
            {
                var image = await _presenter.PhotoAsync(attachment.Id);
                if (IsDisposed || version != _version) { image.Dispose(); return; }
                var thumbnail = new PictureBox { Image = image, Size = new Size(140, 140), SizeMode = PictureBoxSizeMode.Zoom, BackColor = UiColors.Canvas, Margin = new Padding(6) };
                _tips.SetToolTip(thumbnail, attachment.OriginalFileName);
                _photos.Controls.Add(thumbnail);
            }
            _upload.Enabled = true;
            _loading.Text = "Detaylar güncel • QR etiketi hazır";
            await LoadCostAsync();
        }
        catch (Exception exception) { if (!IsDisposed && version == _version) { _loading.Text = "Detaylar yüklenemedi."; UiErrors.Show(exception); } }
    }

    private async Task LoadCostAsync()
    {
        if (_selected is not { } row || _tabs.SelectedTabPage != _costPage || _costLoadedFor == row.Id) return;
        _costLoadedFor = row.Id;
        var version = _version;
        _costPeriod.Text = "Maliyet hesaplanıyor…";
        try
        {
            var to = DateTimeOffset.Now;
            var from = to.AddYears(-1);
            var cost = await _presenter.CostAsync(row.Id, from, to);
            if (IsDisposed || version != _version) return;
            string Money(decimal value) => $"{value:N2} {_presenter.Currency}";
            _costPeriod.Text = $"{from:dd.MM.yyyy} – {to:dd.MM.yyyy} arasında kapatılan iş emirleri\nAlt ekipmanlar dahil değildir.";
            _cost.DataSource = new[]
            {
                new { Kalem = "Kapatılan iş emri", Değer = cost.ClosedWorkOrders.ToString() },
                new { Kalem = "Parça", Değer = Money(cost.PartsCost) },
                new { Kalem = "İşçilik", Değer = Money(cost.LaborCost) },
                new { Kalem = "Toplam", Değer = Money(cost.TotalCost) }
            };
        }
        catch (Exception exception)
        {
            if (IsDisposed || version != _version) return;
            _costLoadedFor = null;
            _costPeriod.Text = "Maliyet yüklenemedi.";
            UiErrors.Show(exception);
        }
    }

    private async Task UploadAsync()
    {
        if (_selected is not { } row) return;
        using var dialog = new OpenFileDialog { Filter = "Fotoğraflar|*.jpg;*.jpeg;*.png", Multiselect = false };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _upload.Enabled = false;
        try
        {
            await _presenter.UploadPhotoAsync(row.Id, dialog.FileName);
            if (!IsDisposed && _selected?.Id == row.Id) await ShowEquipmentAsync(row);
        }
        catch (Exception exception) { if (!IsDisposed) UiErrors.Show(exception); }
        finally { if (!IsDisposed) _upload.Enabled = true; }
    }

    private void PreviewLabel()
    {
        if (_label is not { } label) return;
        using var stream = new MemoryStream(label.QrPng);
        using var image = Image.FromStream(stream);
        using var document = new PrintDocument();
        document.PrintPage += (_, e) =>
        {
            if (e.Graphics is null) return;
            using var font = new Font("Segoe UI", 14, FontStyle.Bold);
            e.Graphics.DrawString($"{label.EquipmentCode}\n{label.EquipmentName}", font, Brushes.Black, 60, 60);
            e.Graphics.DrawImage(image, new Rectangle(60, 125, 220, 220));
        };
        using var preview = new PrintPreviewDialog { Document = document, Width = 900, Height = 700 };
        preview.ShowDialog(this);
    }

    private void ClearPhotos()
    {
        foreach (var control in _photos.Controls.Cast<Control>().ToArray()) { if (control is PictureBox box) box.Image?.Dispose(); control.Dispose(); }
        _photos.Controls.Clear();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { ++_version; _qr.Image?.Dispose(); ClearPhotos(); _tips.Dispose(); }
        base.Dispose(disposing);
    }
}
