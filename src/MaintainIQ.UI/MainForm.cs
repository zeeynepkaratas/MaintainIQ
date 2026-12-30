using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraBars;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraBars.Docking2010;
using DevExpress.XtraBars.Docking2010.Views.Tabbed;
using DevExpress.XtraBars.Navigation;
using Microsoft.Extensions.DependencyInjection;

namespace MaintainIQ.UI;

internal sealed class MainForm : RibbonForm
{
    private const string LightSkin = "Office 2019 Colorful";
    private const string DarkSkin = "Office 2019 Black";

    private readonly MainPresenter _presenter;
    private readonly EngineSettings _settings;
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly GridControl _grid = new() { Dock = DockStyle.Fill };
    private readonly LabelControl _status = new() { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(12, 0, 0, 0) };
    private readonly BarButtonItem _run = new() { Caption = "Şimdi çalıştır" };
    private readonly MetricCards _metrics = new();
    private readonly EmptyState _empty = new()
    {
        Title = "Planlı bakım burada başlıyor",
        Description = "Aktif bakım planlarınız ve yaklaşan vadeleriniz bu alanda görünecek.\nEkipman modülünden tesis envanterinizi oluşturarak başlayın."
    };

    public MainForm(MainPresenter presenter, EngineSettings settings, IServiceProvider services)
    {
        _presenter = presenter;
        _settings = settings;
        Text = $"MaintainIQ • {presenter.SessionTitle}";
        ClientSize = new Size(1200, 760);
        MinimumSize = new Size(960, 600);
        Font = new Font("Segoe UI", 11);
        StartPosition = FormStartPosition.CenterScreen;
        var ribbon = new RibbonControl { Minimized = true };
        var page = new RibbonPage("Bakım yönetimi");
        var group = new RibbonPageGroup("Bakım motoru");
        var refresh = new BarButtonItem { Caption = "Yenile (F5)" };
        _run.ImageOptions.SvgImage = UiDesign.Icon("check");
        refresh.ImageOptions.SvgImage = UiDesign.Icon("refresh");
        ribbon.Items.AddRange([_run, refresh]);
        group.ItemLinks.Add(refresh);
        if (presenter.CanManagePlans) group.ItemLinks.Add(_run);
        page.Groups.Add(group);
        ribbon.Pages.Add(page);
        Ribbon = ribbon;
        IsMdiContainer = true;
        var documents = new DocumentManager { MdiParent = this, View = new TabbedView() };
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 238, BackColor = UiColors.Navy };
        void ScaleSidebar() => sidebar.Width = (int)Math.Ceiling(238 * DeviceDpi / 96f);
        HandleCreated += (_, _) => ScaleSidebar();
        DpiChanged += (_, _) => ScaleSidebar();
        var menu = new AccordionControl { Dock = DockStyle.Fill, ScrollBarMode = ScrollBarMode.Hidden, AllowItemSelection = true };
        menu.Appearance.AccordionControl.BackColor = UiColors.Navy;
        menu.Appearance.Item.Normal.BackColor = UiColors.Navy;
        menu.Appearance.Item.Normal.ForeColor = Color.FromArgb(210, 223, 235);
        menu.Appearance.Item.Normal.Font = new Font("Segoe UI", 11);
        menu.Appearance.Item.Hovered.BackColor = Color.FromArgb(34, 57, 77);
        menu.Appearance.Item.Pressed.BackColor = Color.FromArgb(31, 75, 84);
        menu.Appearance.Item.Pressed.ForeColor = Color.White;
        menu.Appearance.Item.Hovered.ForeColor = Color.White;
        menu.Appearance.Group.Normal.BackColor = UiColors.Navy;
        menu.Appearance.Group.Normal.ForeColor = Color.FromArgb(129, 153, 176);
        menu.Appearance.Group.Normal.Font = new Font("Segoe UI", 8, FontStyle.Bold);
        var operations = new AccordionControlElement { Text = "OPERASYON", Style = ElementStyle.Group, Expanded = true };
        var overview = new AccordionControlElement { Text = "Genel bakış", Style = ElementStyle.Item };
        overview.ImageOptions.SvgImage = UiDesign.Icon("overview");
        var equipment = new AccordionControlElement { Text = "Ekipman", Style = ElementStyle.Item };
        var failures = new AccordionControlElement { Text = "Arızalar", Style = ElementStyle.Item };
        equipment.ImageOptions.SvgImage = UiDesign.Icon("equipment");
        failures.ImageOptions.SvgImage = UiDesign.Icon("failure");
        operations.Elements.Add(overview);
        operations.Elements.Add(equipment);
        operations.Elements.Add(failures);
        menu.Elements.Add(operations);
        overview.Click += (_, _) => MdiChildren.FirstOrDefault(x => x.Text == "Genel bakış")?.Activate();
        equipment.Click += (_, _) => OpenModule<EquipmentForm>(services);
        failures.Click += (_, _) => OpenModule<FailureForm>(services);
        sidebar.Controls.Add(menu);
        sidebar.Controls.Add(new BrandPanel());
        sidebar.Controls.Add(new Label
        {
            Dock = DockStyle.Bottom, Height = 74, Padding = new Padding(24, 14, 12, 0),
            Text = $"OTURUM\n{presenter.SessionTitle}", ForeColor = Color.FromArgb(161, 182, 203),
            Font = new Font("Segoe UI", 9)
        });
        Controls.Add(sidebar);
        var view = new GridView(_grid) { OptionsBehavior = { Editable = false } };
        view.OptionsView.ShowAutoFilterRow = true;
        view.OptionsFind.AlwaysVisible = true;
        UiDesign.Grid(view);
        _grid.MainView = view;
        Controls.Add(_status);
        Controls.Add(ribbon);
        UserLookAndFeel.Default.SetSkinStyle(LightSkin);
        refresh.ItemClick += async (_, _) => await RefreshAsync();
        _run.ItemClick += async (_, _) => await RunEngineAsync();
        _timer.Interval = checked(settings.TimerIntervalMinutes * 60 * 1000);
        _timer.Tick += async (_, _) => await RunEngineAsync();
        KeyPreview = true;
        KeyDown += async (_, e) => { if (e.KeyCode == Keys.F5) { e.Handled = true; await RefreshAsync(); } };
        Shown += async (_, _) =>
        {
            var home = new XtraForm { Text = "Genel bakış", MdiParent = this, BackColor = UiColors.Canvas };
            home.Controls.Add(_grid);
            home.Controls.Add(_metrics);
            home.Controls.Add(new PageHeading
            {
                Eyebrow = "ÇALIŞMA ALANI / GENEL BAKIŞ", Title = "Bakım operasyon merkezi",
                Subtitle = "Ekipmanlarınız, bildirimleriniz ve planlı bakımınız tek bir çalışma alanında."
            });
            home.Controls.Add(_empty);
            _grid.BringToFront();
            home.FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            home.Show();
            await RefreshAsync();
            if (_settings.RunOnStartup) await RunEngineAsync();
            if (!IsDisposed) _timer.Start();
        };
        FormClosed += (_, _) => { _timer.Stop(); _timer.Dispose(); _lifetime.Cancel(); documents.Dispose(); };
    }

    private void OpenModule<T>(IServiceProvider services) where T : XtraForm
    {
        var existing = MdiChildren.OfType<T>().FirstOrDefault();
        if (existing is not null) { existing.Activate(); return; }
        var form = services.GetRequiredService<T>();
        form.MdiParent = this;
        form.Show();
    }

    private async Task RefreshAsync()
    {
        try
        {
            var plans = await _presenter.GetPlansAsync(_lifetime.Token);
            var names = await _presenter.EquipmentNamesAsync();
            if (IsDisposed) return;
            _metrics.Set(new("AKTİF PLANLAR", plans.Count(p => p.IsActive).ToString(), "Planlı bakım programınız", UiColors.Teal),
                new("VADESİ GELEN", plans.Count(p => p.IsDue(DateOnly.FromDateTime(DateTime.Today))).ToString(), "Motor kontrolünü bekleyen planlar", UiColors.Amber),
                new("SAATLİK TAKİP", plans.Count(p => p.IsActive && p.PeriodUnit == MaintainIQ.Domain.Enums.MaintenancePeriodUnit.WorkingHour).ToString(), "Çalışma saati bazlı bakım", UiColors.Teal));
            _empty.Visible = plans.Count == 0;
            _empty.BringToFront();
            _grid.DataSource = plans.Select(p => new
            {
                Ekipman = names.GetValueOrDefault(p.EquipmentId, "Ekipman"), Plan = p.Name, Durum = p.IsActive ? "Aktif" : "Pasif",
                Periyot = $"{p.PeriodValue} {UiLabels.Period(p.PeriodUnit)}", SonrakiVade = p.NextDueDate.ToString("dd.MM.yyyy"),
                Sayaç = p.RecordedOperatingHours, SonrakiSaat = p.NextDueOperatingHours, SonBakım = p.LastDoneAt
            }).ToArray();
            if (_grid.MainView is GridView planView)
            {
                planView.Columns["Plan"].Width = 280;
                planView.Columns["Ekipman"].Width = 200;
                planView.Columns["SonBakım"].Visible = false;
                planView.Columns["Durum"].Width = 65;
            }
            _status.Text = plans.Count == 0 ? "Henüz bakım planı yok • Faz 8 arayüz temeli" : $"{plans.Count} bakım planı • {_presenter.SessionTitle}";
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) { if (!IsDisposed) UiErrors.Show(exception); }
    }

    private async Task RunEngineAsync()
    {
        _run.Enabled = false;
        try
        {
            var result = await _presenter.RunEngineAsync(_lifetime.Token);
            if (result is null || IsDisposed) return;
            await RefreshAsync();
            if (!IsDisposed) _status.Text = $"Son kontrol {DateTime.Now:HH:mm} • {result.CreatedCount} yeni iş emri • {result.AlreadyExistingCount} mevcut • {result.FailedCount} başarısız";
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) { if (!IsDisposed) UiErrors.Show(exception); }
        finally { if (!IsDisposed) _run.Enabled = true; }
    }

    private static void ToggleTheme(object? sender, EventArgs e)
    {
        var lookAndFeel = UserLookAndFeel.Default;
        var nextSkin = lookAndFeel.SkinName == LightSkin ? DarkSkin : LightSkin;
        lookAndFeel.SetSkinStyle(nextSkin);
    }
}
