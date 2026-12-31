using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;

namespace MaintainIQ.UI;

internal abstract class ModuleForm : XtraForm
{
    protected readonly FlowLayoutPanel Toolbar = new() { Dock = DockStyle.Top, AutoSize=true,
        AutoSizeMode=AutoSizeMode.GrowAndShrink, MinimumSize=new Size(0,62),
        Padding = new Padding(20, 10, 12, 10), BackColor = Color.White };
    protected readonly LabelControl Status = new() { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(10, 0, 0, 0) };
    protected readonly PageHeading Heading = new();
    protected readonly MetricCards Metrics = new();
    protected readonly EmptyState Empty = new();
    private readonly UiNotifier _notifier = new();
    private bool _busy;
    private bool _loaded;
    private bool _createRequested;

    protected ModuleForm()
    {
        Font = new Font("Segoe UI", 11);
        BackColor = UiColors.Canvas;
        Status.Appearance.ForeColor = UiColors.Muted;
        Status.Appearance.Font = new Font("Segoe UI", 9);
        Controls.Add(Status);
        Controls.Add(Toolbar);
        Controls.Add(Metrics);
        Controls.Add(Heading);
        Controls.Add(Empty);
        TextChanged += (_, _) => { Heading.Title = Text; Heading.Invalidate(); };
        KeyPreview = true;
        KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.F5) { e.Handled = true; await ExecuteAsync(ReloadAsync); }
            else if (e is { Control: true, KeyCode: Keys.N } && NewRecord is { } create) { e.Handled = true; await ExecuteAsync(create); }
        };
        Shown += async (_, _) =>
        {
            await ExecuteAsync(ReloadAsync);
            _loaded = true;
            if (_createRequested) RequestNewRecord();
        };
    }

    /// <summary>İlk yükleme sürüyorsa yeni kayıt penceresi yükleme bitince açılır.</summary>
    internal async void RequestNewRecord()
    {
        _createRequested = !_loaded;
        if (_loaded && !IsDisposed && NewRecord is { } create) await ExecuteAsync(create);
    }

    internal Task RefreshAsync() => ExecuteAsync(ReloadAsync);

    /// <summary>Ctrl+N; yeni kayıt yetkisi yoksa boş kalır.</summary>
    protected Func<Task>? NewRecord { get; init; }
    protected abstract Task LoadAsync();
    protected Task ReloadAsync() => WithOverlayAsync(LoadAsync);
    protected Task WithOverlayAsync(Func<Task> action) => UiOverlay.RunAsync(this, action);

    protected void Notify(string title, string text)
    {
        if (!IsDisposed) _notifier.Show(this, title, text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _notifier.Dispose();
        base.Dispose(disposing);
    }

    protected SimpleButton Action(string text, Func<Task> action, bool visible = true, string? icon = null, bool primary = false)
    {
        var button = new SimpleButton { Text = text, AutoSize = true, Visible = visible, Margin = new Padding(0, 0, 8, 6) };
        primary |= text is "Yeni ekipman" or "Arıza bildir";
        UiDesign.Button(button, primary, text is "Sil" or "İptal et");
        icon ??= text switch
        {
            "Yeni ekipman" or "Arıza bildir" => "add", "Düzenle" => "edit", "Taşı" => "move",
            "Sil" => "delete", "Dışa aktar" => "export", "Düzeni kaydet" => "save",
            "Kabul et" or "İş emri oluştur" or "Çözüldü" => "check", "Kart / ağaç" => "overview", "Fotoğraflar" => "equipment", _ => "refresh"
        };
        button.ImageOptions.SvgImage = UiDesign.Icon(icon, primary ? Color.White : null);
        button.ImageOptions.SvgImageSize = new Size(18, 18);
        button.Click += async (_, _) => await ExecuteAsync(action);
        Toolbar.Controls.Add(button);
        return button;
    }

    /// <summary>Her liste ekranında aynı düzen ve dışa aktarma düğmeleri.</summary>
    protected void ListActions(ListGrid grid, string fileName)
    {
        Action("Düzeni kaydet", () => { grid.SaveLayout(); Status.Text = "Kişisel tablo düzeni kaydedildi."; return Task.CompletedTask; });
        Action("Dışa aktar", () =>
        {
            if (GridExport.Prompt(this, "MaintainIQ-" + fileName, grid, Text)) Status.Text = "Tablo dışa aktarıldı.";
            return Task.CompletedTask;
        });
    }

    protected void ShowEmpty(bool visible, string title, string description)
    {
        Empty.Title = title;
        Empty.Description = description;
        Empty.Visible = visible;
        if (visible) Empty.BringToFront();
        Empty.Invalidate();
    }

    protected bool Confirm(string text, string title) =>
        XtraMessageBox.Show(this, text, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    /// <summary>Yazma işlemi: gösterge, yenileme ve bildirim tek yerde.</summary>
    protected async Task SaveAsync(Func<Task> action, string title, string text)
    {
        await WithOverlayAsync(action);
        await ReloadAsync();
        Notify(title, text);
    }

    protected async Task ExecuteAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        Toolbar.Enabled = false;
        UseWaitCursor = true;
        try { await action(); }
        catch (Exception exception) { if (!IsDisposed) UiErrors.Show(exception); }
        finally { if (!IsDisposed) { Toolbar.Enabled = true; UseWaitCursor = false; } _busy = false; }
    }

    protected static GridView ConfigureGrid(GridControl grid)
    {
        var view = new GridView(grid);
        view.OptionsBehavior.Editable = false;
        view.OptionsView.ShowAutoFilterRow = true;
        view.OptionsFind.AlwaysVisible = true;
        view.OptionsView.ShowFooter = true;
        UiDesign.Grid(view);
        grid.MainView = view;
        return view;
    }
}
