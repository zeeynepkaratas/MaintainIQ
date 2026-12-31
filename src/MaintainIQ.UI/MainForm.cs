using DevExpress.XtraBars;
using DevExpress.XtraBars.Docking2010;
using DevExpress.XtraBars.Docking2010.Views.Tabbed;
using DevExpress.XtraBars.Navigation;
using DevExpress.XtraBars.Ribbon;
using DevExpress.XtraEditors;
using Microsoft.Extensions.DependencyInjection;

namespace MaintainIQ.UI;

/// <summary>Kabuk: role göre menü, sekmeli modüller, bakım motoru zamanlayıcısı ve oturum işlemleri.</summary>
internal sealed class MainForm : RibbonForm
{
    private readonly MainPresenter _presenter;
    private readonly IServiceProvider _services;
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly LabelControl _status = new() { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(12, 0, 0, 0) };
    private readonly UiNotifier _notifier = new();
    private readonly DocumentManager _documents;
    private readonly BarButtonItem _run = new() { Caption = "Bakım motorunu çalıştır" };
    private readonly Dictionary<Type, AccordionControlElement> _links = [];
    private readonly AccordionControl _menu;
    private readonly HashSet<Type> _allowed;

    /// <summary>Kullanıcı oturumu kapattıysa giriş ekranı yeniden açılır.</summary>
    public bool SignedOut { get; private set; }

    public MainForm(MainPresenter presenter, EngineSettings settings, Navigator navigator, IServiceProvider services)
    {
        _presenter = presenter;
        _services = services;
        Text = $"MaintainIQ • {presenter.SessionTitle}";
        ClientSize = new Size(1440, 860);
        MinimumSize = new Size(1040, 640);
        Font = new Font("Segoe UI", 11);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        IsMdiContainer = true;
        KeyPreview = true;
        var modules = presenter.Modules;
        _allowed = modules.Select(x => x.Form).ToHashSet();
        navigator.Handler = Open;
        _documents = new DocumentManager { MdiParent = this, View = new TabbedView() };
        _menu = BuildMenu(modules);
        Controls.Add(BuildSidebar());
        _status.Appearance.Font = new Font("Segoe UI", 9);
        _status.Appearance.ForeColor = UiColors.Muted;
        _status.Text = "Bakım motoru bu oturumda henüz çalışmadı.";
        Controls.Add(_status);
        var ribbon = BuildRibbon();
        Controls.Add(ribbon);
        Ribbon = ribbon;
        _run.ItemClick += async (_, _) => await RunEngineAsync(manual: true);
        _timer.Interval = checked(settings.TimerIntervalMinutes * 60 * 1000);
        _timer.Tick += async (_, _) => await RunEngineAsync();
        MdiChildActivate += (_, _) => { if (ActiveMdiChild is { } child && _links.TryGetValue(child.GetType(), out var link)) _menu.SelectedElement = link; };
        Shown += async (_, _) =>
        {
            if (Open(typeof(DashboardForm)) is { } home)
                home.FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            if (settings.RunOnStartup) await RunEngineAsync();
            if (!IsDisposed) _timer.Start();
        };
        FormClosed += (_, _) =>
        {
            navigator.Handler = null;
            _timer.Dispose();
            _lifetime.Cancel();
            _documents.Dispose();
            _notifier.Dispose();
            presenter.SignOut();
        };
    }

    private RibbonControl BuildRibbon()
    {
        var ribbon = new RibbonControl { Minimized = true };
        ribbon.ShowApplicationButton = DevExpress.Utils.DefaultBoolean.False;
        BarButtonItem Item(string caption, string icon, Func<Task> action)
        {
            var item = new BarButtonItem { Caption = caption };
            item.ImageOptions.SvgImage = UiDesign.Icon(icon);
            item.ItemClick += async (_, _) => await TryAsync(action);
            ribbon.Items.Add(item);
            return item;
        }
        _run.ImageOptions.SvgImage = UiDesign.Icon("play");
        ribbon.Items.Add(_run);
        var page = new RibbonPage("İşlemler");
        var tools = new RibbonPageGroup("Araçlar");
        tools.ItemLinks.Add(Item("QR ile ekipman bul", "qr", FindByQrAsync));
        if (_presenter.CanManagePlans) tools.ItemLinks.Add(_run);
        var session = new RibbonPageGroup("Oturum");
        session.ItemLinks.Add(Item("Parolamı değiştir", "key", ChangePasswordAsync));
        session.ItemLinks.Add(Item("Oturumu kapat", "exit", SignOutAsync));
        page.Groups.Add(tools);
        page.Groups.Add(session);
        ribbon.Pages.Add(page);
        return ribbon;
    }

    private AccordionControl BuildMenu(IReadOnlyList<ModuleLink> modules)
    {
        var menu = new AccordionControl { Dock = DockStyle.Fill, ScrollBarMode = ScrollBarMode.Touch, AllowItemSelection = true };
        menu.Appearance.AccordionControl.BackColor = UiColors.Navy;
        menu.Appearance.Item.Normal.BackColor = UiColors.Navy;
        menu.Appearance.Item.Normal.ForeColor = Color.FromArgb(210, 223, 235);
        menu.Appearance.Item.Normal.Font = new Font("Segoe UI", 11);
        menu.Appearance.Item.Hovered.Font = menu.Appearance.Item.Pressed.Font = menu.Appearance.Item.Normal.Font;
        menu.Appearance.Item.Hovered.BackColor = Color.FromArgb(34, 57, 77);
        menu.Appearance.Item.Hovered.ForeColor = Color.White;
        menu.Appearance.Item.Pressed.BackColor = Color.FromArgb(31, 75, 84);
        menu.Appearance.Item.Pressed.ForeColor = Color.White;
        menu.Appearance.Group.Normal.BackColor = UiColors.Navy;
        menu.Appearance.Group.Normal.ForeColor = Color.FromArgb(129, 153, 176);
        menu.Appearance.Group.Normal.Font = new Font("Segoe UI", 8, FontStyle.Bold);
        foreach (var group in modules.GroupBy(x => x.Group))
        {
            var header = new AccordionControlElement { Text = group.Key, Style = ElementStyle.Group, Expanded = true };
            foreach (var module in group)
            {
                var item = new AccordionControlElement { Text = module.Text, Style = ElementStyle.Item };
                item.ImageOptions.SvgImage = UiDesign.Icon(module.Icon, Color.FromArgb(57, 213, 188));
                item.Click += (_, _) => Open(module.Form);
                header.Elements.Add(item);
                _links[module.Form] = item;
            }
            menu.Elements.Add(header);
        }
        return menu;
    }

    private Panel BuildSidebar()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 238, BackColor = UiColors.Navy };
        void ScaleSidebar() => sidebar.Width = (int)Math.Ceiling(238 * DeviceDpi / 96f);
        HandleCreated += (_, _) => ScaleSidebar();
        DpiChanged += (_, _) => ScaleSidebar();
        sidebar.Controls.Add(_menu);
        sidebar.Controls.Add(new BrandPanel());
        sidebar.Controls.Add(new Label
        {
            Dock = DockStyle.Bottom, Height = 74, Padding = new Padding(24, 14, 12, 0), AutoEllipsis = true,
            Text = $"OTURUM\n{_presenter.SessionTitle}", ForeColor = Color.FromArgb(161, 182, 203), Font = new Font("Segoe UI", 9)
        });
        return sidebar;
    }

    private ModuleForm? Open(Type type)
    {
        if (IsDisposed || !_allowed.Contains(type)) return null;
        if (MdiChildren.FirstOrDefault(x => x.GetType() == type) is ModuleForm existing) { existing.Activate(); return existing; }
        var form = (ModuleForm)_services.GetRequiredService(type);
        form.MdiParent = this;
        form.Show();
        return form;
    }

    private async Task FindByQrAsync()
    {
        using var dialog = new TextDialog("QR ile ekipman bul", "QR içeriği *", "QR kodunu okutun veya içeriğini yapıştırın.", 500);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var id = await _presenter.FindByQrAsync(dialog.Value);
        if (Open(typeof(EquipmentForm)) is EquipmentForm form) await form.ShowRecordAsync(id);
    }

    private async Task ChangePasswordAsync()
    {
        using var dialog = new ChangePasswordDialog("Parolamı değiştir", true);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        await _presenter.ChangePasswordAsync(dialog.Current, dialog.New);
        _notifier.Show(this, "Parola değişti", "Sonraki girişte yeni parolanızı kullanın.");
    }

    private Task SignOutAsync()
    {
        if (XtraMessageBox.Show(this, "Oturum kapatılsın mı?", "Oturumu kapat", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            SignedOut = true;
            Close();
        }
        return Task.CompletedTask;
    }

    private static async Task TryAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception exception) { UiErrors.Show(exception); }
    }

    private async Task RunEngineAsync(bool manual = false)
    {
        _run.Enabled = false;
        try
        {
            var result = await _presenter.RunEngineAsync(_lifetime.Token);
            if (result is null || IsDisposed) return;
            _status.Text = $"Bakım motoru • Son kontrol {DateTime.Now:HH:mm} • {result.CreatedCount} yeni iş emri • {result.AlreadyExistingCount} mevcut • {result.FailedCount} başarısız";
            if (result.CreatedCount > 0)
                foreach (var module in MdiChildren.OfType<ModuleForm>().Where(x => x is DashboardForm or WorkOrderForm or CalendarForm)) await module.RefreshAsync();
            if (!IsDisposed && EngineNotice.Create(result, manual) is { } notice) _notifier.Show(this, notice.Title, notice.Text);
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            if (IsDisposed) return;
            // Zamanlayıcı her saat pencere açmasın; elle çalıştırmada hata doğrudan gösterilir.
            _status.Text = $"Bakım motoru {DateTime.Now:HH:mm} kontrolünü tamamlayamadı.";
            if (manual) UiErrors.Show(exception); else UiErrors.Log(exception);
        }
        finally { if (!IsDisposed) _run.Enabled = true; }
    }
}
