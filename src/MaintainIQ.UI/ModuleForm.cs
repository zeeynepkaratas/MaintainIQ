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
    private bool _busy;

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
        KeyDown += async (_, e) => { if (e.KeyCode == Keys.F5) { e.Handled = true; await ExecuteAsync(ReloadAsync); } };
        Shown += async (_, _) => await ExecuteAsync(ReloadAsync);
    }

    protected abstract Task ReloadAsync();
    protected SimpleButton Action(string text, Func<Task> action, bool visible = true)
    {
        var button = new SimpleButton { Text = text, AutoSize = true, Visible = visible, Margin = new Padding(0, 0, 8, 6) };
        var primary = text == "Yeni ekipman" || text == "Arıza bildir";
        UiDesign.Button(button, primary, text == "Sil");
        var icon = text switch
        {
            "Yeni ekipman" or "Arıza bildir" => "add", "Düzenle" => "edit", "Taşı" => "move",
            "Sil" => "delete", "Dışa aktar" => "export", "Düzeni kaydet" => "save",
            "Kabul et" or "İş emri oluştur" => "check", "Kart / ağaç" => "overview", "Fotoğraflar" => "equipment", _ => "refresh"
        };
        button.ImageOptions.SvgImage = UiDesign.Icon(icon);
        button.ImageOptions.SvgImageSize = new Size(18, 18);
        button.Click += async (_, _) => await ExecuteAsync(action);
        Toolbar.Controls.Add(button);
        return button;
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
