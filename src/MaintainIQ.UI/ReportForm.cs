using System.Data;
using DevExpress.Drawing.Printing;
using DevExpress.Drawing;
using DevExpress.XtraEditors;
using DevExpress.XtraPrinting;
using DevExpress.XtraPrinting.Preview;
using DevExpress.XtraReports.UI;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Reporting;
using MaintainIQ.Services.WorkOrders;

namespace MaintainIQ.UI;

internal sealed class ReportPresenter(IReportService reports, IEquipmentService equipment, IWorkOrderService orders)
{
    public Task<IReadOnlyList<EquipmentTreeItemDto>> EquipmentAsync() => equipment.GetTreeAsync();
    public Task<IReadOnlyList<WorkOrderListItemDto>> OrdersAsync() =>
        orders.GetListAsync(new WorkOrderFilter(From: DateOnly.FromDateTime(DateTime.Today.AddYears(-1))));
    public async Task<XtraReport> BuildAsync(ReportRequest request) => new TableReport(await reports.BuildAsync(request));
    public async Task<XtraReport> WorkOrderAsync(int id) => new WorkOrderReport(await reports.BuildWorkOrderFormAsync(id));

    public async Task PreviewWorkOrderAsync(Form owner, int id)
    {
        XtraReport? report = null;
        await UiOverlay.RunAsync(owner, async () => report = await WorkOrderAsync(id));
        using (report)
        using (var tool = new ReportPrintTool(report)) tool.ShowRibbonPreviewDialog(owner, DevExpress.LookAndFeel.UserLookAndFeel.Default);
    }
}

internal sealed class ReportForm : ModuleForm
{
    private readonly ReportPresenter _presenter;
    private readonly ListBoxControl _kinds = new() { Dock = DockStyle.Fill };
    private readonly DocumentViewer _viewer = new() { Dock = DockStyle.Fill };
    private readonly DateEdit _from = FilterBar.Date(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-11));
    private readonly DateEdit _to = FilterBar.Date(DateTime.Today);
    private readonly LookUpEdit _equipment = UiEditors.Lookup([], 0, "Tüm tesis");
    private readonly LookUpEdit _order = UiEditors.Lookup([], 0, "İş emri seçin");
    private readonly ComboBoxEdit _status = UiEditors.Combo(Enum.GetValues<FailureStatus>()
        .Select(x => new Option<FailureStatus?>(x, UiLabels.Failure(x))).Prepend(new Option<FailureStatus?>(null, "Tüm durumlar")));
    private XtraReport? _report;

    public ReportForm(ReportPresenter presenter)
    {
        _presenter = presenter;
        Text = "Raporlar";
        Heading.Title = "Raporlar";
        Heading.Subtitle = "Raporu ve kapsamını seçin, önizleyin, PDF veya Excel olarak kaydedin.";
        Metrics.Visible = false;
        _kinds.Appearance.Font = new Font("Segoe UI", 11);
        _kinds.ItemHeight = 44;
        _kinds.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
        _kinds.Items.AddRange(new object[]
        {
            new Option<ReportKind>(ReportKind.WorkOrderForm, "İş emri formu (QR)"), new Option<ReportKind>(ReportKind.MonthlyCost, "Aylık bakım maliyeti"),
            new Option<ReportKind>(ReportKind.Failures, "Arıza raporu"), new Option<ReportKind>(ReportKind.MaintenancePlans, "Bakım planı durumu"),
            new Option<ReportKind>(ReportKind.Stock, "Stok durumu"), new Option<ReportKind>(ReportKind.TechnicianWorkload, "Teknisyen iş yükü")
        });
        var list = new Panel { Dock = DockStyle.Left, Width = 240, Padding = new Padding(10), BackColor = Color.White };
        list.Controls.Add(_kinds);
        Controls.Add(_viewer);
        Controls.Add(list);
        var filters = new FilterBar().Field("Başlangıç", _from, 120).Field("Bitiş", _to, 120).Field("Ekipman ve alt ekipmanları", _equipment, 230)
            .Field("Arıza durumu", _status, 140).Field("İş emri", _order, 300);
        Controls.Add(filters);
        Controls.SetChildIndex(filters, Controls.GetChildIndex(Toolbar));
        list.BringToFront();
        _viewer.BringToFront();
        _kinds.SelectedIndexChanged += (_, _) => UpdateFilters();
        Action("Önizle", ReloadAsync, icon: "report", primary: true);
        Action("PDF kaydet", () => ExportAsync("pdf"), icon: "export");
        Action("Excel kaydet", () => ExportAsync("xlsx"), icon: "export");
        _kinds.SelectedIndex = 1;
    }

    private ReportKind Kind => ((Option<ReportKind>)_kinds.SelectedItem).Value;

    // Yalnızca seçili raporda etkisi olan alanlar açıktır.
    private void UpdateFilters()
    {
        _order.Enabled = Kind == ReportKind.WorkOrderForm;
        _from.Enabled = Kind is ReportKind.MonthlyCost or ReportKind.Failures or ReportKind.TechnicianWorkload;
        _to.Enabled = _from.Enabled || Kind == ReportKind.MaintenancePlans;
        _equipment.Enabled = Kind is ReportKind.MonthlyCost or ReportKind.Failures or ReportKind.MaintenancePlans;
        _status.Enabled = Kind == ReportKind.Failures;
        SetReport(null);
        Status.Text = "“Önizle” ile raporu oluşturun.";
    }

    protected override async Task LoadAsync()
    {
        if (_equipment.Properties.DataSource is Option<int>[] { Length: 0 })
        {
            var tree = await _presenter.EquipmentAsync();
            var orders = await _presenter.OrdersAsync();
            if (IsDisposed) return;
            UiEditors.Fill(_equipment, tree.Select(x => new Option<int>(x.Id, $"{x.Code} • {x.Name}")).Prepend(new Option<int>(0, "Tüm tesis")));
            UiEditors.Fill(_order, orders.Select(x => new Option<int>(x.Id, $"{x.Number} • {x.EquipmentName}")));
        }
        if (Kind == ReportKind.WorkOrderForm && _order.Id() == 0) throw new DomainValidationException("İş emri formu için bir iş emri seçin.");
        var report = Kind == ReportKind.WorkOrderForm ? await _presenter.WorkOrderAsync(_order.Id())
            : await _presenter.BuildAsync(new(Kind, DateOnly.FromDateTime(_from.DateTime), DateOnly.FromDateTime(_to.DateTime),
                _equipment.Enabled && _equipment.Id() > 0 ? _equipment.Id() : null, _status.Enabled ? _status.Value<FailureStatus?>() : null));
        if (IsDisposed) { report.Dispose(); return; }
        report.CreateDocument();
        SetReport(report);
        Status.Text = $"{report.DisplayName} • {report.Pages.Count} sayfa";
    }

    private void SetReport(XtraReport? report)
    {
        var old = _report;
        _report = report;
        _viewer.DocumentSource = report;
        old?.Dispose();
    }

    private async Task ExportAsync(string extension)
    {
        if (_report is null) await ReloadAsync();
        if (_report is not { } report) return;
        using var dialog = new SaveFileDialog { Filter = extension == "pdf" ? "PDF|*.pdf" : "Excel|*.xlsx", FileName = "MaintainIQ-" + report.Name, AddExtension = true, DefaultExt = extension };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (extension == "pdf") report.ExportToPdf(dialog.FileName); else report.ExportToXlsx(dialog.FileName);
        Status.Text = $"Rapor kaydedildi: {Path.GetFileName(dialog.FileName)}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) SetReport(null);
        base.Dispose(disposing);
    }
}

/// <summary>Ortak kurumsal sayfa: başlık, oluşturma zamanı ve sayfa numarası.</summary>
internal abstract class BrandedReport : XtraReport
{
    protected readonly DetailBand Body = new() { HeightF = 0 };
    protected readonly ReportHeaderBand Intro = new();
    protected float PageInner => PageWidth - Margins.Left - Margins.Right;

    protected BrandedReport(string name, string title, bool landscape)
    {
        Name = name;
        DisplayName = title;
        PaperKind = DXPaperKind.A4;
        Landscape = landscape;
        Margins = new DXMargins(50, 50, 50, 50);
        Font = new DXFont("Segoe UI", 9);
        var footer = new PageFooterBand { HeightF = 28 };
        footer.Controls.Add(new XRPageInfo { PageInfo = PageInfo.DateTime, TextFormatString = "Oluşturma: {0:dd.MM.yyyy HH:mm}", BoundsF = new RectangleF(0, 8, 300, 20), ForeColor = UiColors.Muted });
        footer.Controls.Add(new XRPageInfo { PageInfo = PageInfo.NumberOfTotal, TextFormatString = "Sayfa {0} / {1}", BoundsF = new RectangleF(PageInner - 200, 8, 200, 20), TextAlignment = TextAlignment.TopRight, ForeColor = UiColors.Muted });
        Bands.AddRange([Intro, Body, footer]);
    }

    protected static XRLabel Label(string text, float x, float y, float width, float height, float size = 9, bool bold = false, Color? color = null) => new()
    {
        Text = text, BoundsF = new RectangleF(x, y, width, height), Font = new DXFont("Segoe UI", size, bold ? DXFontStyle.Bold : DXFontStyle.Regular),
        ForeColor = color ?? UiColors.Ink, Multiline = true, Padding = new PaddingInfo(0, 0, 0, 0)
    };

    protected static XRTableCell Cell(string text, float width, bool header, TextAlignment alignment = TextAlignment.MiddleLeft) => new()
    {
        Text = text, WidthF = width, TextAlignment = alignment, Padding = new PaddingInfo(6, 6, 4, 4), Multiline = true,
        Font = new DXFont("Segoe UI", header ? 8.5f : 9, header ? DXFontStyle.Bold : DXFontStyle.Regular),
        ForeColor = header ? Color.White : UiColors.Ink, BackColor = header ? UiColors.Navy : Color.Transparent,
        Borders = BorderSide.Bottom, BorderColor = UiColors.Line
    };
}

internal sealed class TableReport : BrandedReport
{
    public TableReport(ReportTable table) : base(FileName(table.Title), table.Title, table.Columns.Count > 6)
    {
        var width = PageInner;
        Intro.HeightF = 92;
        Intro.Controls.AddRange([Label("MaintainIQ", 0, 0, 200, 18, 9, true, UiColors.Teal), Label(table.Title, 0, 18, width, 32, 17, true), Label(table.Scope, 0, 54, width, 22, 9.5f, false, UiColors.Muted)]);
        var total = (float)table.Columns.Sum(x => x.Weight);
        var header = new XRTable { BoundsF = new RectangleF(0, 0, width, 28) };
        var line = new XRTable { BoundsF = new RectangleF(0, 0, width, 26) };
        var headerRow = new XRTableRow();
        var row = new XRTableRow();
        var data = new DataTable();
        header.BeginInit();
        line.BeginInit();
        for (var i = 0; i < table.Columns.Count; i++)
        {
            var column = table.Columns[i];
            var alignment = column.Kind is ReportColumnKind.Money or ReportColumnKind.Number ? TextAlignment.MiddleRight : TextAlignment.MiddleLeft;
            data.Columns.Add("C" + i, column.Kind switch { ReportColumnKind.Money => typeof(decimal), ReportColumnKind.Number => typeof(int), ReportColumnKind.Date => typeof(DateTime), _ => typeof(string) });
            headerRow.Cells.Add(Cell(column.Caption, width * column.Weight / total, true, alignment));
            var cell = Cell("", width * column.Weight / total, false, alignment);
            cell.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "Text", $"[C{i}]"));
            cell.TextFormatString = column.Kind switch { ReportColumnKind.Money => "{0:N2}", ReportColumnKind.Number => "{0:N0}", ReportColumnKind.Date => "{0:dd.MM.yyyy HH:mm}", _ => "" };
            row.Cells.Add(cell);
        }
        header.Rows.Add(headerRow);
        line.Rows.Add(row);
        header.EndInit();
        line.EndInit();
        foreach (var values in table.Rows) data.Rows.Add(values.Select(x => x ?? DBNull.Value).ToArray());
        var pageHeader = new PageHeaderBand { HeightF = 28 };
        pageHeader.Controls.Add(header);
        Body.HeightF = 26;
        Body.Controls.Add(line);
        var summary = new ReportFooterBand { HeightF = 44 };
        summary.Controls.Add(Label(table.Rows.Count == 0 ? "Seçilen kapsamda kayıt yok." : table.Summary, 0, 12, width, 30, 10, true));
        Bands.AddRange([pageHeader, summary]);
        DataSource = data;
    }

    private static string FileName(string title) => new(title.Normalize(System.Text.NormalizationForm.FormD).Replace('ı', 'i')
        .Where(char.IsAsciiLetterOrDigit).ToArray());
}

internal sealed class WorkOrderReport : BrandedReport
{
    public WorkOrderReport(MaintainIQ.Services.Reporting.WorkOrderForm form) : base("IsEmri-" + form.Detail.Order.Number, "İş emri formu", false)
    {
        var order = form.Detail.Order;
        var width = PageInner;
        Intro.Controls.AddRange([Label("MaintainIQ", 0, 0, 200, 18, 9, true, UiColors.Teal), Label("İş emri formu", 0, 18, 400, 32, 17, true), Label(order.Number, 0, 52, 450, 22, 11, true)]);
        if (form.Label is { QrPng.Length: > 0 } label)
        {
            using var stream = new MemoryStream(label.QrPng);
            Intro.Controls.Add(new XRPictureBox { ImageSource = new DevExpress.XtraPrinting.Drawing.ImageSource(new Bitmap(stream)), BoundsF = new RectangleF(width - 120, 0, 120, 120), Sizing = ImageSizeMode.ZoomImage });
            Intro.Controls.Add(Label("Ekipman QR etiketi", width - 130, 120, 130, 16, 8, false, UiColors.Muted));
        }
        var y = 140f;
        void Pair(string a, string av, string b, string bv)
        {
            var half = width / 2;
            foreach (var (x, caption, value) in new[] { (0f, a, av), (half, b, bv) })
            {
                Intro.Controls.Add(Label(caption, x, y, half - 10, 16, 8, true, UiColors.Muted));
                Intro.Controls.Add(Label(value, x, y + 16, half - 10, 22, 10.5f));
            }
            y += 46;
        }
        static string Date(DateTimeOffset? value) => value is { } x ? x.LocalDateTime.ToString("dd.MM.yyyy HH:mm") : "—";
        Pair("EKİPMAN", $"{order.EquipmentCode} • {order.EquipmentName}", "DURUM", UiLabels.WorkOrder(order.Status));
        Pair("ÖNCELİK", UiLabels.Priority(order.Priority), "TÜR", order.IsPreventive ? "Planlı bakım" : "Düzeltici");
        Pair("TEKNİSYEN", order.TechnicianName ?? "Atanmadı", "PLANLANAN", $"{Date(order.PlannedStartAt)} – {Date(order.PlannedEndAt)}");
        Pair("BAŞLANGIÇ", Date(order.ActualStartAt), "TAMAMLANMA", Date(order.CompletedAt));
        Intro.Controls.Add(Label("AÇIKLAMA", 0, y, width, 16, 8, true, UiColors.Muted));
        Intro.Controls.Add(Label(order.Description, 0, y + 16, width, 48, 10));
        y += 74;
        var table = new XRTable { BoundsF = new RectangleF(0, y, width, 28 + 26 * Math.Max(1, form.Detail.Parts.Count)) };
        table.BeginInit();
        void Row(bool header, params (string Text, float Share, bool Right)[] cells)
        {
            var row = new XRTableRow();
            foreach (var (text, share, right) in cells) row.Cells.Add(Cell(text, width * share, header, right ? TextAlignment.MiddleRight : TextAlignment.MiddleLeft));
            table.Rows.Add(row);
        }
        Row(true, ("Parça", .5f, false), ("Miktar", .14f, true), ("Birim", .18f, true), ("Tutar", .18f, true));
        foreach (var part in form.Detail.Parts)
            Row(false, ($"{part.Code} • {part.Name}", .5f, false), ($"{part.Quantity:0.##}", .14f, true), ($"{part.UnitCost:N2} {part.Currency}", .18f, true), ($"{part.Quantity * part.UnitCost:N2} {part.Currency}", .18f, true));
        if (form.Detail.Parts.Count == 0) Row(false, ("Parça kullanılmadı.", 1f, false));
        table.EndInit();
        Intro.Controls.Add(table);
        y += table.HeightF + 14;
        Intro.Controls.Add(Label($"Parça {form.PartsCost:N2} • İşçilik {form.LaborCost:N2} ({order.LaborMinutes} dk) • Toplam {form.TotalCost:N2} {form.Currency}", 0, y, width, 22, 10.5f, true));
        y += 60;
        foreach (var (x, caption) in new[] { (0f, "Teknisyen imza"), (width / 2 + 10, "Sorumlu imza") })
        {
            Intro.Controls.Add(new XRLine { BoundsF = new RectangleF(x, y, width / 2 - 20, 2), ForeColor = UiColors.Muted });
            Intro.Controls.Add(Label(caption, x, y + 6, width / 2 - 20, 18, 9, false, UiColors.Muted));
        }
        Intro.HeightF = y + 30;
    }
}
