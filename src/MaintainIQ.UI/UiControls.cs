using System.ComponentModel;
using System.Drawing.Drawing2D;
using DevExpress.Utils;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Base;
using DevExpress.XtraGrid.Views.Grid;

namespace MaintainIQ.UI;

/// <summary>
/// Satır sınıfından sütun üreten ortak liste. Sütunlar bir kez kurulur; yenileme kullanıcının
/// düzenini ve seçili satırı korur. Satırdaki [Browsable(false)] alanlar gösterilmez.
/// </summary>
internal sealed class ListGrid : GridControl
{
    private readonly GridLayoutFile? _layout;
    private readonly Dictionary<string, Func<object, Color?>> _marks = [];
    private bool _ready;

    /// <param name="layoutPath">Kişisel düzen dosyası; küçük yardımcı listelerde boş bırakılır.</param>
    public ListGrid(string? layoutPath = null, bool compact = false)
    {
        Dock = DockStyle.Fill;
        View = new GridView(this);
        MainView = View;
        View.OptionsBehavior.Editable = false;
        UiDesign.Grid(View);
        View.OptionsView.ShowGroupPanel = !compact;
        View.OptionsView.ShowAutoFilterRow = !compact;
        View.OptionsFind.AlwaysVisible = !compact;
        if (compact)
        {
            View.OptionsView.ShowIndicator = false;
            View.RowHeight = 34;
            View.OptionsMenu.EnableColumnMenu = false;
            View.BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder;
        }
        _layout = layoutPath is null ? null : GridLayoutFile.For(View, layoutPath);
        View.CustomDrawCell += DrawMark;
        View.DoubleClick += (_, _) =>
        {
            var hit = View.CalcHitInfo(PointToClient(MousePosition));
            if (hit.InRow && View.GetRow(hit.RowHandle) is { } row) RowOpened?.Invoke(this, row);
        };
    }

    public GridView View { get; }
    public event EventHandler<object>? RowOpened;
    public T? Current<T>() where T : class => View.GetFocusedRow() as T;
    public void SaveLayout() => _layout?.Save();

    /// <summary>Hücre metninin soluna renkli işaret koyar; anlamı her zaman metin de taşır.</summary>
    public ListGrid Mark<T>(string field, Func<T, Color?> color) where T : class
    {
        _marks[field] = row => row is T item ? color(item) : null;
        return this;
    }

    public void Bind<T>(IReadOnlyList<T> rows, string? keyField = "Id", Action<GridView>? firstTime = null) where T : class
    {
        var key = _ready && keyField is not null ? View.GetFocusedRowCellValue(keyField) ?? KeyOf(View.GetFocusedRow(), keyField) : null;
        DataSource = rows;
        if (!_ready)
        {
            View.PopulateColumns();
            foreach (DevExpress.XtraGrid.Columns.GridColumn column in View.Columns)
            {
                var type = Nullable.GetUnderlyingType(column.ColumnType) ?? column.ColumnType;
                if (type == typeof(DateTime)) Format(column, FormatType.DateTime, "dd.MM.yyyy HH:mm");
                if (type == typeof(decimal)) Format(column, FormatType.Numeric, "#,0.##");
            }
            View.OptionsView.ColumnAutoWidth = false;
            firstTime?.Invoke(View);
            View.OptionsView.ColumnAutoWidth = true;
            _layout?.TryRestore();
            _ready = true;
        }
        if (key is null) return;
        for (var handle = 0; handle < View.DataRowCount; handle++)
            if (Equals(KeyOf(View.GetRow(handle), keyField!), key)) { View.FocusedRowHandle = handle; break; }
    }

    public bool Select<T>(Func<T, bool> match) where T : class
    {
        View.ActiveFilter.Clear();
        View.ApplyFindFilter("");
        for (var handle = 0; handle < View.DataRowCount; handle++)
            if (View.GetRow(handle) is T row && match(row)) { View.FocusedRowHandle = handle; View.MakeRowVisible(handle); return true; }
        return false;
    }

    private static object? KeyOf(object? row, string field) => row?.GetType().GetProperty(field)?.GetValue(row);

    private static void Format(DevExpress.XtraGrid.Columns.GridColumn column, FormatType type, string format)
    {
        column.DisplayFormat.FormatType = type;
        column.DisplayFormat.FormatString = format;
    }

    private void DrawMark(object sender, RowCellCustomDrawEventArgs e)
    {
        if (e.Column is null || e.RowHandle < 0 || !_marks.TryGetValue(e.Column.FieldName, out var color)
            || View.GetRow(e.RowHandle) is not { } row || color(row) is not { } value) return;
        var scale = DeviceDpi / 96f;
        e.Appearance.FillRectangle(e.Cache, e.Bounds);
        var size = 9 * scale;
        var dot = new RectangleF(e.Bounds.X + 8 * scale, e.Bounds.Y + (e.Bounds.Height - size) / 2, size, size);
        e.Cache.SmoothingMode = SmoothingMode.AntiAlias;
        e.Cache.FillEllipse(e.Cache.GetSolidBrush(value), dot);
        e.Cache.SmoothingMode = SmoothingMode.Default;
        var offset = (int)(24 * scale);
        e.Appearance.DrawString(e.Cache, e.DisplayText, new Rectangle(e.Bounds.X + offset, e.Bounds.Y, e.Bounds.Width - offset, e.Bounds.Height));
        e.Handled = true;
    }
}

/// <summary>Başlıklı beyaz kart. İçerik yoksa gövdede açıklama gösterir.</summary>
internal sealed class Card : Panel
{
    private readonly Label _message = new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = UiColors.Muted, Visible = false,
        Font = new Font("Segoe UI", 10), BackColor = Color.White
    };

    public Card(string title, string subtitle, Control content)
    {
        Dock = DockStyle.Fill;
        Margin = new Padding(7);
        Padding = new Padding(16, 12, 16, 12);
        BackColor = Color.White;
        DoubleBuffered = true;
        content.Dock = DockStyle.Fill;
        Controls.Add(content);
        Controls.Add(_message);
        Controls.Add(new Label { Text = subtitle, Dock = DockStyle.Top, AutoSize = false, Height = 24, ForeColor = UiColors.Muted, Font = new Font("Segoe UI", 9), AutoEllipsis = true });
        Controls.Add(new Label { Text = title, Dock = DockStyle.Top, AutoSize = false, Height = 28, ForeColor = UiColors.Ink, Font = new Font("Segoe UI", 12, FontStyle.Bold), AutoEllipsis = true });
        Content = content;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Control Content { get; }

    /// <summary>null: içerik gösterilir; metin: boş/hata açıklaması gösterilir.</summary>
    public void SetMessage(string? text)
    {
        _message.Text = text ?? "";
        _message.Visible = text is not null;
        Content.Visible = text is null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var border = new Pen(UiColors.Line);
        e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}

/// <summary>Etiketli alanlardan oluşan ortak filtre satırı.</summary>
internal sealed class FilterBar : FlowLayoutPanel
{
    public FilterBar()
    {
        Dock = DockStyle.Top;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Color.White;
        Padding = new Padding(20, 6, 12, 8);
    }

    public FilterBar Field(string caption, Control control, int width)
    {
        var panel = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 0, 10, 0) };
        panel.Controls.Add(new Label { Text = caption, AutoSize = true, ForeColor = UiColors.Muted, Font = new Font("Segoe UI", 9), Margin = new Padding(0, 0, 0, 2) });
        control.Width = width;
        control.Margin = new Padding(0, 0, 0, 4);
        control.MinimumSize = new Size(width, 30);
        panel.Controls.Add(control);
        Controls.Add(panel);
        return this;
    }

    public SimpleButton Button(string text, bool primary = false)
    {
        var button = new SimpleButton { Text = text, AutoSize = true, Margin = new Padding(0, 18, 8, 0) };
        UiDesign.Button(button, primary);
        Controls.Add(button);
        return button;
    }

    public static DateEdit Date(DateTime value)
    {
        var edit = new DateEdit { DateTime = value };
        edit.Properties.DisplayFormat.FormatType = FormatType.DateTime;
        edit.Properties.DisplayFormat.FormatString = "dd.MM.yyyy";
        edit.Properties.EditFormat.FormatType = FormatType.DateTime;
        edit.Properties.EditFormat.FormatString = "dd.MM.yyyy";
        edit.Properties.AllowNullInput = DefaultBoolean.False;
        return edit;
    }
}

/// <summary>Seçenek metnini değerinden ayıran küçük tür; ComboBoxEdit ve LookUpEdit ile kullanılır.</summary>
internal sealed record Option<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

internal static class UiEditors
{
    public static ComboBoxEdit Combo<T>(IEnumerable<Option<T>> options, int selected = 0)
    {
        var combo = new ComboBoxEdit();
        combo.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        combo.Properties.Items.AddRange(options.Cast<object>().ToArray());
        combo.SelectedIndex = selected;
        return combo;
    }

    public static T Value<T>(this ComboBoxEdit combo) => ((Option<T>)combo.SelectedItem).Value;

    public static void Choose<T>(this ComboBoxEdit combo, T value) =>
        combo.SelectedIndex = combo.Properties.Items.Cast<Option<T>>().ToList().FindIndex(x => Equals(x.Value, value));

    /// <summary>Aranabilir liste; değer 0 "seçilmedi" anlamına gelir.</summary>
    public static LookUpEdit Lookup(IEnumerable<Option<int>> options, int selected = 0, string prompt = "Seçin")
    {
        var lookup = new LookUpEdit();
        Fill(lookup, options);
        lookup.Properties.NullText = prompt;
        lookup.EditValue = selected > 0 ? selected : null;
        return lookup;
    }

    public static void Fill(LookUpEdit lookup, IEnumerable<Option<int>> options)
    {
        lookup.Properties.DataSource = options.ToArray();
        lookup.Properties.ValueMember = "Value";
        lookup.Properties.DisplayMember = "Text";
        lookup.Properties.Columns.Clear();
        lookup.Properties.Columns.Add(new DevExpress.XtraEditors.Controls.LookUpColumnInfo("Text", ""));
        lookup.Properties.ShowHeader = false;
        lookup.Properties.SearchMode = DevExpress.XtraEditors.Controls.SearchMode.AutoSearch;
    }

    public static int Id(this LookUpEdit lookup) => lookup.EditValue is int id ? id : 0;

    public static SpinEdit Number(decimal value, decimal minimum, decimal maximum, int decimals = 0)
    {
        var edit = new SpinEdit();
        edit.Properties.MinValue = minimum;
        edit.Properties.MaxValue = maximum;
        edit.Properties.IsFloatValue = decimals > 0;
        edit.Properties.Mask.EditMask = "N" + decimals;
        edit.Properties.Mask.UseMaskAsDisplayFormat = true;
        edit.Value = value;
        return edit;
    }

    public static IEnumerable<Option<Domain.Enums.Priority>> Priorities() =>
        Enum.GetValues<Domain.Enums.Priority>().Select(x => new Option<Domain.Enums.Priority>(x, UiLabels.Priority(x)));
}

/// <summary>Tek ölçekli, sade grafikler. Birden çok seride gösterge vardır; tek seride başlık yeterlidir.</summary>
internal static class UiCharts
{
    public sealed record SeriesData(string Name, Color Color, IReadOnlyList<(string Label, double Value)> Points);

    public static ChartControl Create() => new()
    {
        Dock = DockStyle.Fill, BorderOptions = { Visibility = DefaultBoolean.False }, BackColor = Color.White,
        // Dar kartlarda eksen adlarının kendiliğinden gizlenmesini önler.
        AutoLayout = false, CrosshairEnabled = DefaultBoolean.True, AnimationStartMode = ChartAnimationMode.None
    };

    public static void Bars(ChartControl chart, bool stacked, bool rotated, bool labels, string format, params SeriesData[] data)
    {
        chart.Series.Clear();
        foreach (var item in data)
        {
            var series = new Series(item.Name, stacked ? ViewType.StackedBar : ViewType.Bar) { ArgumentScaleType = ScaleType.Qualitative };
            foreach (var (label, value) in item.Points) series.Points.Add(new SeriesPoint(label, value));
            var view = (BarSeriesView)series.View;
            view.Color = item.Color;
            view.BarWidth = 0.55;
            view.Border.Color = Color.White;
            view.Border.Visibility = DefaultBoolean.True;
            view.FillStyle.FillMode = DevExpress.XtraCharts.FillMode.Solid;
            series.LabelsVisibility = labels ? DefaultBoolean.True : DefaultBoolean.False;
            series.Label.TextPattern = "{V:" + format + "}";
            series.Label.TextColor = UiColors.Ink;
            series.Label.BackColor = Color.Transparent;
            series.Label.Border.Visibility = DefaultBoolean.False;
            series.Label.LineVisibility = DefaultBoolean.False;
            if (series.Label is SideBySideBarSeriesLabel side) side.Position = BarSeriesLabelPosition.Top;
            series.CrosshairLabelPattern = "{S}: {V:" + format + "}";
            chart.Series.Add(series);
        }
        Finish(chart, rotated, format, data.Length > 1);
    }

    public static void Lines(ChartControl chart, string format, params SeriesData[] data)
    {
        chart.Series.Clear();
        foreach (var item in data)
        {
            var series = new Series(item.Name, ViewType.Line) { ArgumentScaleType = ScaleType.Qualitative };
            foreach (var (label, value) in item.Points) series.Points.Add(new SeriesPoint(label, value));
            var view = (LineSeriesView)series.View;
            view.Color = item.Color;
            view.LineStyle.Thickness = 2;
            view.MarkerVisibility = DefaultBoolean.True;
            view.LineMarkerOptions.Size = 8;
            series.CrosshairLabelPattern = "{S}: {V:" + format + "}";
            chart.Series.Add(series);
        }
        Finish(chart, false, format, data.Length > 1);
    }

    /// <summary>Yüzde göstergesi: dolu dilim değeri, gri dilim kalanı gösterir.</summary>
    public static void Gauge(ChartControl chart, decimal? percent, Color color)
    {
        chart.Series.Clear();
        var value = (double)Math.Clamp(percent ?? 0, 0, 100);
        var series = new Series("Gösterge", ViewType.Doughnut);
        series.Points.Add(new SeriesPoint("Gerçekleşen", value) { Color = color });
        series.Points.Add(new SeriesPoint("Kalan", 100 - value) { Color = UiColors.Line });
        series.LabelsVisibility = DefaultBoolean.False;
        var view = (DoughnutSeriesView)series.View;
        view.HoleRadiusPercent = 76;
        view.TotalLabel.Visible = true;
        view.TotalLabel.TextPattern = percent is null ? "Veri yok" : $"%{percent:0.#}";
        view.TotalLabel.DXFont = new DevExpress.Drawing.DXFont("Segoe UI", 15, DevExpress.Drawing.DXFontStyle.Bold);
        view.TotalLabel.TextColor = UiColors.Ink;
        chart.Series.Add(series);
        chart.Legend.Visibility = DefaultBoolean.False;
        chart.CrosshairEnabled = DefaultBoolean.False;
    }

    private static void Finish(ChartControl chart, bool rotated, string format, bool legend)
    {
        chart.Legend.Visibility = legend ? DefaultBoolean.True : DefaultBoolean.False;
        chart.Legend.AlignmentHorizontal = LegendAlignmentHorizontal.Left;
        chart.Legend.AlignmentVertical = LegendAlignmentVertical.TopOutside;
        chart.Legend.Direction = LegendDirection.LeftToRight;
        chart.Legend.Border.Visibility = DefaultBoolean.False;
        chart.Legend.TextColor = UiColors.Muted;
        if (chart.Diagram is not XYDiagram diagram) return;
        diagram.Rotated = rotated;
        diagram.DefaultPane.BorderVisible = false;
        diagram.AxisX.Reverse = rotated;
        diagram.AxisX.Tickmarks.Visible = false;
        diagram.AxisX.Tickmarks.MinorVisible = false;
        diagram.AxisX.Color = UiColors.Line;
        diagram.AxisX.Label.TextColor = UiColors.Muted;
        diagram.AxisY.Label.TextColor = UiColors.Muted;
        diagram.AxisY.Label.TextPattern = "{V:" + format + "}";
        diagram.AxisY.Color = Color.Transparent;
        diagram.AxisY.GridLines.Color = UiColors.Line;
        diagram.AxisY.Tickmarks.Visible = false;
        diagram.AxisY.Tickmarks.MinorVisible = false;
        diagram.AxisY.WholeRange.AlwaysShowZeroLevel = true;
        diagram.AxisY.NumericScaleOptions.AutoGrid = true;
    }
}
