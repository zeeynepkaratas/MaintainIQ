using System.Drawing.Drawing2D;
using System.Text;
using System.ComponentModel;
using DevExpress.Utils.Svg;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid.Views.Grid;

namespace MaintainIQ.UI;

internal static class UiColors
{
    public static readonly Color Navy = Color.FromArgb(18, 32, 50);
    public static readonly Color Ink = Color.FromArgb(30, 47, 66);
    public static readonly Color Muted = Color.FromArgb(106, 122, 139);
    public static readonly Color Canvas = Color.FromArgb(244, 247, 251);
    public static readonly Color Line = Color.FromArgb(226, 233, 240);
    public static readonly Color Teal = Color.FromArgb(0, 133, 128);
    public static readonly Color TealSoft = Color.FromArgb(229, 246, 243);
    public static readonly Color Amber = Color.FromArgb(180, 108, 23);
    public static readonly Color Red = Color.FromArgb(188, 59, 68);

    // Grafik serileri: sabit sırayla kullanılır; renk körlüğü ayrımı doğrulanmıştır.
    public static readonly Color Series1 = Color.FromArgb(0, 144, 137);
    public static readonly Color Series2 = Color.FromArgb(201, 116, 26);
    public static readonly Color Series3 = Color.FromArgb(61, 111, 182);

    public static Color Of(MaintainIQ.Domain.Enums.WorkOrderStatus status) => status switch
    {
        MaintainIQ.Domain.Enums.WorkOrderStatus.Assigned => Color.FromArgb(25, 118, 210),
        MaintainIQ.Domain.Enums.WorkOrderStatus.InProgress => Color.FromArgb(245, 124, 0),
        MaintainIQ.Domain.Enums.WorkOrderStatus.WaitingForParts => Color.FromArgb(251, 192, 45),
        MaintainIQ.Domain.Enums.WorkOrderStatus.Completed => Color.FromArgb(102, 187, 106),
        MaintainIQ.Domain.Enums.WorkOrderStatus.Closed => Color.FromArgb(46, 125, 50),
        MaintainIQ.Domain.Enums.WorkOrderStatus.Cancelled => Color.FromArgb(229, 115, 115),
        _ => Color.FromArgb(158, 158, 158)
    };

    public static Color Of(MaintainIQ.Domain.Enums.Priority priority) => priority switch
    {
        MaintainIQ.Domain.Enums.Priority.Critical => Color.FromArgb(211, 47, 47),
        MaintainIQ.Domain.Enums.Priority.High => Color.FromArgb(245, 124, 0),
        MaintainIQ.Domain.Enums.Priority.Normal => Color.FromArgb(25, 118, 210),
        _ => Color.FromArgb(158, 158, 158)
    };

    public static Color Of(MaintainIQ.Domain.Enums.FailureSeverity severity) => Of((MaintainIQ.Domain.Enums.Priority)(int)severity);
}

internal static class UiDesign
{
    private static readonly Color DisabledText = Color.FromArgb(150, 163, 177);

    // Painted controls already scale their graphics from 96-DPI coordinates.
    // Point fonts would apply the monitor DPI a second time.
    public static Font PaintFont(float points, FontStyle style = FontStyle.Regular) =>
        new("Segoe UI", points * 96f / 72f, style, GraphicsUnit.Pixel);

    public static void Button(SimpleButton button, bool primary = false, bool danger = false)
    {
        button.Height = 38;
        button.MinimumSize = new Size(82, 38);
        button.Padding = new Padding(10, 0, 10, 0);
        button.Appearance.Font = new Font("Segoe UI", 10, primary ? FontStyle.Bold : FontStyle.Regular);
        // Skin devre dışı renkleri okunaksız çizdiği için iki durumun rengi de burada belirlenir.
        void Paint()
        {
            button.Appearance.BackColor = !button.Enabled ? UiColors.Canvas : primary ? UiColors.Teal : Color.White;
            button.Appearance.ForeColor = !button.Enabled ? DisabledText : primary ? Color.White : danger ? UiColors.Red : UiColors.Ink;
            button.AppearanceDisabled.Assign(button.Appearance);
        }
        button.EnabledChanged += (_, _) => Paint();
        Paint();
        button.Appearance.Options.UseBackColor = true;
        button.Appearance.Options.UseForeColor = true;
    }

    public static void Grid(GridView view)
    {
        view.Appearance.Row.Font = new Font("Segoe UI", 10);
        view.Appearance.Row.ForeColor = UiColors.Ink;
        view.Appearance.HeaderPanel.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        view.Appearance.HeaderPanel.ForeColor = UiColors.Muted;
        view.Appearance.HeaderPanel.BackColor = UiColors.Canvas;
        view.Appearance.EvenRow.BackColor = Color.FromArgb(249, 251, 253);
        view.Appearance.FocusedRow.BackColor = UiColors.TealSoft;
        view.Appearance.FocusedRow.ForeColor = UiColors.Ink;
        view.Appearance.HideSelectionRow.BackColor = UiColors.TealSoft;
        view.OptionsView.EnableAppearanceEvenRow = true;
        view.OptionsSelection.EnableAppearanceFocusedCell = false;
        view.OptionsView.ShowVerticalLines = DevExpress.Utils.DefaultBoolean.False;
        view.RowHeight = 38;
        view.ColumnPanelRowHeight = 40;
        view.OptionsFind.FindNullPrompt = "Listede ara…";
        view.GroupPanelText = "Gruplamak için bir sütun başlığını buraya sürükleyin";
    }

    /// <summary>Sağ bölüme sabit genişlik verir; form ilk gösterildiğinde gerçek boyuta göre hesaplanır.</summary>
    public static void KeepRight(SplitContainer split, Form owner, int width) => owner.Shown += (_, _) =>
    {
        split.FixedPanel = FixedPanel.Panel2;
        var distance = split.Width - Math.Min((int)(width * owner.DeviceDpi / 96f), split.Width / 2);
        if (distance > split.Panel1MinSize && distance < split.Width - split.Panel2MinSize) split.SplitterDistance = distance;
    };

    public static SvgImage Icon(string name, Color? color = null)
    {
        var path = name switch
        {
            "equipment" => "<rect x='4' y='5' width='16' height='14' rx='3'/><path d='M8 2v3m8-3v3M8 19v3m8-3v3M2 9h2m16 0h2M2 15h2m16 0h2'/><path d='M9 9h6v6H9z'/>",
            "failure" => "<path d='M12 3 2 21h20L12 3Z'/><path d='M12 9v5m0 3v1'/>",
            "refresh" => "<path d='M20 11a8 8 0 1 0-2 6M20 4v7h-7'/>",
            "add" => "<path d='M12 5v14M5 12h14'/>",
            "edit" => "<path d='m4 16 12-12 4 4L8 20H4v-4Z'/>",
            "move" => "<path d='M12 2v20M2 12h20M8 6l4-4 4 4M8 18l4 4 4-4M6 8l-4 4 4 4M18 8l4 4-4 4'/>",
            "delete" => "<path d='M4 6h16M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7m4-7v7'/>",
            "export" => "<path d='M12 3v12m-5-5 5 5 5-5M4 16v5h16v-5'/>",
            "save" => "<path d='M4 3h13l3 3v15H4V3Z'/><path d='M8 3v6h8V3M8 21v-8h8v8'/>",
            "workorder" => "<path d='M8 4H5v17h14V4h-3'/><path d='M8 2h8v4H8zM8 11h8M8 15h5'/>",
            "stock" => "<path d='m12 2 9 5v10l-9 5-9-5V7l9-5Z'/><path d='m3 7 9 5 9-5M12 12v10'/>",
            "people" => "<circle cx='9' cy='8' r='4'/><path d='M2 21c0-4 3-6 7-6s7 2 7 6M16 4a4 4 0 0 1 0 8M22 21c0-3-1-5-4-6'/>",
            "calendar" => "<rect x='3' y='5' width='18' height='16' rx='2'/><path d='M3 10h18M8 2v5m8-5v5M8 14h3m3 0h2M8 17h3'/>",
            "plan" => "<circle cx='12' cy='12' r='9'/><path d='M12 7v5l4 2'/>",
            "chart" => "<path d='M3 21h18M6 17v-6m5 6V5m5 12V9m5 8v-4'/>",
            "report" => "<path d='M5 2h10l4 4v16H5V2Z'/><path d='M14 2v5h5M8 12h8M8 16h8'/>",
            "advisor" => "<path d='M9 18h6M10 22h4M8 15a7 7 0 1 1 8 0v3H8v-3Z'/>",
            "admin" => "<path d='M12 2 4 5v6c0 5 3 9 8 11 5-2 8-6 8-11V5l-8-3Z'/><path d='m9 12 2 2 4-4'/>",
            "key" => "<circle cx='8' cy='15' r='5'/><path d='M12 11 21 2m-5 5 3 3'/>",
            "exit" => "<path d='M10 3H4v18h6M15 7l5 5-5 5M9 12h11'/>",
            "qr" => "<path d='M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h3v3h-3zM18 18h3v3h-3z'/>",
            "play" => "<path d='M6 3v18l15-9L6 3Z'/>",
            "close" => "<path d='M5 5l14 14M19 5 5 19'/>",
            "comment" => "<path d='M3 4h18v13H9l-5 4v-4H3V4Z'/>",
            "check" => "<path d='m4 12 5 5L20 6'/>",
            _ => "<rect x='3' y='3' width='7' height='7' rx='1'/><rect x='14' y='3' width='7' height='7' rx='1'/><rect x='3' y='14' width='7' height='7' rx='1'/><rect x='14' y='14' width='7' height='7' rx='1'/>"
        };
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24'><g fill='none' stroke='{ColorTranslator.ToHtml(color ?? UiColors.Teal)}' stroke-width='1.7' stroke-linecap='round' stroke-linejoin='round'>{path}</g></svg>"));
        return SvgImage.FromStream(stream);
    }
}

internal abstract class DpiPaintControl : Control
{
    private readonly int _logicalHeight;
    protected DpiPaintControl(int logicalHeight = 0)
    {
        _logicalHeight = logicalHeight;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        if (logicalHeight > 0) { Dock = DockStyle.Top; Height = logicalHeight; }
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateDpiHeight();
    }
    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateDpiHeight();
        Invalidate();
    }
    private void UpdateDpiHeight()
    {
        if (_logicalHeight > 0) Height = (int)Math.Ceiling(_logicalHeight * DeviceDpi / 96f);
    }
}

internal sealed class PageHeading : DpiPaintControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Eyebrow { get; set; } = "MAINTAINIQ / OPERASYON";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get; set; } = "";
    public PageHeading() : base(116) { BackColor = UiColors.Canvas; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var scale = DeviceDpi / 96f;
        e.Graphics.ScaleTransform(scale, scale);
        using var eyebrow = UiDesign.PaintFont(8, FontStyle.Bold);
        using var title = UiDesign.PaintFont(23, FontStyle.Bold);
        using var subtitle = UiDesign.PaintFont(10);
        using var teal = new SolidBrush(UiColors.Teal);
        using var ink = new SolidBrush(UiColors.Ink);
        using var muted = new SolidBrush(UiColors.Muted);
        using var singleLine = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        var width = Math.Max(1, Width / scale - 48);
        e.Graphics.DrawString(Eyebrow, eyebrow, teal, new RectangleF(24, 16, width, 18), singleLine);
        e.Graphics.DrawString(Title, title, ink, new RectangleF(21, 34, width + 3, 43), singleLine);
        e.Graphics.DrawString(Subtitle, subtitle, muted, new RectangleF(24, 79, width, 34));
    }
}

internal sealed record Metric(string Label, string Value, string Detail, Color Accent);

internal sealed class MetricCards : DpiPaintControl
{
    private Metric[] _metrics = [];
    public void Set(params Metric[] metrics) { _metrics = metrics; Invalidate(); }
    public MetricCards() : base(128) { BackColor = UiColors.Canvas; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var scale = DeviceDpi / 96f;
        e.Graphics.ScaleTransform(scale, scale);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var width = Width / scale;
        var height = Height / scale;
        var count = _metrics.Length;
        if (count == 0) return;
        var cardWidth = (width - 48 - (count - 1) * 14) / count;
        if (cardWidth < 48 || height < 50) return;
        using var labelFont = UiDesign.PaintFont(9, FontStyle.Bold);
        using var valueFont = UiDesign.PaintFont(cardWidth < 190 ? 18 : 24, FontStyle.Bold);
        using var detailFont = UiDesign.PaintFont(9);
        using var singleLine = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using var detailFormat = new StringFormat { Trimming = StringTrimming.EllipsisWord };
        using var border = new Pen(UiColors.Line);
        using var ink = new SolidBrush(UiColors.Ink);
        using var muted = new SolidBrush(UiColors.Muted);
        for (var i = 0; i < count; i++)
        {
            var metric = _metrics[i];
            var x = 24 + i * (cardWidth + 14);
            var rect = new RectangleF(x, 3, cardWidth, height - 17);
            using var path = Rounded(rect, 12);
            e.Graphics.FillPath(Brushes.White, path);
            e.Graphics.DrawPath(border, path);
            using var accent = new SolidBrush(metric.Accent);
            e.Graphics.FillRectangle(accent, x + 18, 20, 3, 16);
            e.Graphics.DrawString(metric.Label, labelFont, muted, new RectangleF(x + 30, 18, cardWidth - 42, 19), singleLine);
            e.Graphics.DrawString(metric.Value, valueFont, ink, x + 17, 36);
            e.Graphics.DrawString(metric.Detail, detailFont, muted, new RectangleF(x + 20, 80, cardWidth - 32, 30), detailFormat);
        }
    }
    private static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class BrandPanel : DpiPaintControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Session { get; set; } = "Bakım operasyon merkezi";
    public BrandPanel() : base(120) { BackColor = UiColors.Navy; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var scale = DeviceDpi / 96f;
        e.Graphics.ScaleTransform(scale, scale);
        using var accent = new SolidBrush(Color.FromArgb(57, 213, 188));
        e.Graphics.FillRectangle(accent, 24, 26, 5, 30);
        using var title = UiDesign.PaintFont(21, FontStyle.Bold);
        using var caption = UiDesign.PaintFont(9);
        using var muted = new SolidBrush(Color.FromArgb(161, 182, 203));
        using var singleLine = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        e.Graphics.DrawString("MaintainIQ", title, Brushes.White, new RectangleF(36, 20, Math.Max(1, Width / scale - 48), 42), singleLine);
        e.Graphics.DrawString(Session, caption, muted, new RectangleF(24, 69, Math.Max(1, Width / scale - 48), 22), singleLine);
        using var line = new Pen(Color.FromArgb(43, 61, 80));
        e.Graphics.DrawLine(line, 24, 100, Width / scale - 24, 100);
    }
}

internal sealed class EmptyState : DpiPaintControl
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "Henüz kayıt yok";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Description { get; set; } = "Yeni bir kayıt ekleyerek başlayın.";
    public EmptyState() { DoubleBuffered = true; Dock = DockStyle.Fill; BackColor = Color.White; Visible = false; }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var scale = DeviceDpi / 96f;
        e.Graphics.ScaleTransform(scale, scale);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var x = Width / scale / 2;
        var y = Math.Max(32, Height / scale / 2 - 76);
        using var soft = new SolidBrush(UiColors.TealSoft);
        using var accent = new Pen(UiColors.Teal, 2);
        using var line = new Pen(UiColors.Line, 3);
        e.Graphics.FillEllipse(soft, x - 36, y, 72, 72);
        e.Graphics.DrawRectangle(accent, x - 16, y + 20, 32, 34);
        e.Graphics.DrawLine(accent, x - 9, y + 30, x + 9, y + 30);
        e.Graphics.DrawLine(accent, x - 9, y + 38, x + 9, y + 38);
        e.Graphics.DrawLine(accent, x - 9, y + 46, x + 3, y + 46);
        using var title = UiDesign.PaintFont(16, FontStyle.Bold);
        using var body = UiDesign.PaintFont(10);
        using var ink = new SolidBrush(UiColors.Ink);
        using var muted = new SolidBrush(UiColors.Muted);
        using var format = new StringFormat { Alignment = StringAlignment.Center };
        e.Graphics.DrawString(Title, title, ink, new RectangleF(24, y + 91, Width / scale - 48, 35), format);
        e.Graphics.DrawString(Description, body, muted, new RectangleF(24, y + 132, Width / scale - 48, 64), format);
    }
}
