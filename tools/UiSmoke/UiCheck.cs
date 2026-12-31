using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraTreeList;
using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.UI;

// SQL, oturum ve kullanıcı etkileşimi gerektirmeyen arayüz kontrolleri. Gerçek kayıt doğrulaması yapmaz.
internal static class UiCheck
{
    private static readonly List<string> Failures = [];
    private static int _count;

    public static int Run()
    {
        var directory = Directory.CreateTempSubdirectory("maintainiq-ui-check").FullName;
        try
        {
            Check("Ekipman formu doğrulaması", EquipmentValidation);
            Check("Arıza formu doğrulaması", FailureValidation);
            Check("Parola kuralları", PasswordRules);
            Check("Motor bildirimi", EngineNotices);
            Check("Bakım planı tablosu: düzen ve dışa aktarma", () => PlanGrid(directory));
            Check("Ekipman ağacı: düzen ve dışa aktarma", () => EquipmentTree(directory));
            Check("Bozuk düzen dosyası", () => BrokenLayout(directory));
            Check("Ekipman kartları", Cards);
            Check("Sonraki bakım metinleri", MaintenanceLabels);
            Check("Role göre menü", RoleMenus);
            Check("İş emri eylemleri", OrderActions);
            Check("Takvim kayıtları", CalendarItems);
            Check("Plan ve kullanıcı formu doğrulaması", ManagementValidation);
            Check("Raporlar: PDF ve Excel", () => Reports(directory));
            Check("Veri yokken KPI", EmptyKpi);
            Check("Ana sayfa: hatalı bölüm diğerlerini engellemez", DashboardErrors);
        }
        finally { Directory.Delete(directory, true); }
        Console.WriteLine($"UI kontrolü: {_count - Failures.Count}/{_count} başarılı");
        foreach (var failure in Failures) Console.Error.WriteLine(failure);
        return Failures.Count == 0 ? 0 : 1;
    }

    private static void Check(string name, Action action)
    {
        _count++;
        try { action(); Console.WriteLine($"[OK] {name}"); }
        catch (Exception exception) { Failures.Add($"[HATA] {name}: {exception}"); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void EquipmentValidation()
    {
        EquipmentTreeItemDto Item(string name, string location) => new() { Id = 5, Code = "E-5", Name = name, Location = location };
        int Invalid(EquipmentTreeItemDto? item)
        {
            using var editor = new EquipmentEditor(item, []);
            editor.CreateControl();
            return editor.Validation.Validate() ? 0 : editor.Validation.GetInvalidControls().Count;
        }
        Require(Invalid(null) == 3, "Boş formda kod, ad ve konum hatalı olmalı.");
        Require(Invalid(Item("Pompa", "   ")) == 1, "Yalnızca boşluk içeren konum reddedilmeli.");
        Require(Invalid(Item(new string('x', 161), "Hat")) == 1, "160 karakteri aşan ad reddedilmeli.");
        Require(Invalid(Item("Pompa", "Hat")) == 0, "Geçerli ekipman kabul edilmeli.");
    }

    private static void FailureValidation()
    {
        using var editor = new FailureEditor([], []);
        editor.CreateControl();
        Require(!editor.Validation.Validate(), "Boş arıza formu reddedilmeli.");
        Require(editor.Validation.GetInvalidControls().Count == 3, "Ekipman, neden ve açıklama hatalı olmalı.");
    }

    private static void PasswordRules()
    {
        Require(LoginForm.PasswordError("", false) is not null, "Boş parola reddedilmeli.");
        Require(LoginForm.PasswordError("kisa", true) is not null, "İlk kurulumda kısa parola reddedilmeli.");
        Require(LoginForm.PasswordError("kisa", false) is null, "Normal girişte uzunluk kuralı uygulanmamalı.");
        Require(LoginForm.PasswordError("yeterli-parola", true) is null, "Yeterli parola kabul edilmeli.");
    }

    private static void EngineNotices()
    {
        PlanGenerationResult Result(params PlanGenerationOutcome[] outcomes) => new(DateTimeOffset.Now,
            outcomes.Select(x => new PlanGenerationItem(1, new DateOnly(2026, 12, 31), x)).ToArray());
        Require(EngineNotice.Create(Result(), false) is null, "Otomatik ve sonuçsuz çalışma bildirim üretmemeli.");
        Require(EngineNotice.Create(Result(), true) is not null, "Elle çalıştırma yanıt vermeli.");
        Require(EngineNotice.Create(Result(PlanGenerationOutcome.AlreadyExists), false) is null, "Mevcut iş emri bildirilmemeli.");
        Require(EngineNotice.Create(Result(PlanGenerationOutcome.Created), false)!.Text.StartsWith("1 "), "Oluşan iş emri bildirilmeli.");
        Require(EngineNotice.Create(Result(PlanGenerationOutcome.Created, PlanGenerationOutcome.Failed), false)!.Text.StartsWith("1 plan işlenemedi"), "Hata öncelikli olmalı.");
    }

    private static void PlanGrid(string directory)
    {
        var plan = new MaintenancePlan(1, "Aylık kontrol", 1, MaintenancePeriodUnit.Month, Priority.Normal, 30, new DateOnly(2027, 1, 15), DateTimeOffset.UtcNow);
        var row = new PlanGridRow(plan, "Pompa");
        Require(row.NextDue == new DateTime(2027, 1, 15) && row.Period == "1 ay" && row.State == "Aktif", "Plan satırı eşlemesi hatalı.");
        (Form Host, GridControl Grid, GridView View) Create()
        {
            var host = Host();
            var grid = new GridControl { Dock = DockStyle.Fill };
            var view = new GridView(grid);
            grid.MainView = view;
            host.Controls.Add(grid);
            grid.DataSource = new[] { row };
            grid.ForceInitialize();
            if (view.Columns.Count == 0) view.PopulateColumns();
            return (host, grid, view);
        }
        var path = Path.Combine(directory, "1", "plans.xml");
        var first = Create();
        using (first.Host)
        {
            Require(first.View.Columns["NextDue"].GetCaption() == "Sonraki vade", "Türkçe sütun başlığı eksik.");
            Require(!GridLayoutFile.For(first.View, path).TryRestore(), "Kayıt yokken düzen yüklenmemeli.");
            first.View.Columns["Name"].Visible = false;
            GridLayoutFile.For(first.View, path).Save();
            foreach (var extension in new[] { "xlsx", "pdf", "csv" }) Exported(directory, "plans." + extension, file => GridExport.Save(first.Grid, file, "Bakım planları"));
        }
        var csv = File.ReadAllText(Path.Combine(directory, "plans.csv"));
        Require(csv.Contains("Pompa") && csv.Contains("Sonraki vade"), "Plan CSV çıktısı eksik: " + csv);
        var second = Create();
        using (second.Host)
        {
            Require(second.View.Columns["Name"].Visible, "Varsayılan düzende plan adı görünmeli.");
            Require(GridLayoutFile.For(second.View, path).TryRestore() && !second.View.Columns["Name"].Visible, "Kaydedilen düzen geri yüklenmedi.");
        }
    }

    private static TreeList Tree(Form host)
    {
        var tree = new TreeList { Dock = DockStyle.Fill, KeyFieldName = "Id", ParentFieldName = "ParentId" };
        host.Controls.Add(tree);
        EquipmentForm.ShowStatusText(tree);
        tree.DataSource = new EquipmentTreeItemDto[]
        {
            new() { Id = 1, Code = "T-1", Name = "Tesis", Location = "Merkez", Status = EquipmentStatus.Operational },
            new() { Id = 2, ParentId = 1, Code = "P-1", Name = "Pompa", Location = "Hat 1", Status = EquipmentStatus.Faulty }
        };
        tree.ForceInitialize();
        tree.PopulateColumns();
        tree.ExpandAll();
        return tree;
    }

    private static void EquipmentTree(string directory)
    {
        var path = Path.Combine(directory, "1", "equipment.xml");
        using (var host = Host())
        {
            var tree = Tree(host);
            tree.Columns["Location"].Visible = false;
            GridLayoutFile.For(tree, path).Save();
            foreach (var extension in new[] { "xlsx", "pdf", "csv" }) Exported(directory, "equipment." + extension, file => GridExport.Save(tree, file, "Ekipman"));
        }
        var csv = File.ReadAllText(Path.Combine(directory, "equipment.csv"));
        Require(csv.Contains("Pompa") && csv.Contains("Arızalı"), "CSV çıktısında alt ekipman veya Türkçe durum yok: " + csv);
        Require(WorkbookText(Path.Combine(directory, "equipment.xlsx")).Contains("Arızalı"), "Excel çıktısında Türkçe durum yok.");
        using (var host = Host())
        {
            var tree = Tree(host);
            Require(GridLayoutFile.For(tree, path).TryRestore() && !tree.Columns["Location"].Visible, "Ağaç düzeni geri yüklenmedi.");
            Require(tree.AllNodesCount == 2, "Düzen yüklemesi kayıtları kaybetti.");
        }
    }

    private static string WorkbookText(string path)
    {
        using var archive = System.IO.Compression.ZipFile.OpenRead(path);
        return string.Concat(archive.Entries.Where(x => x.FullName.StartsWith("xl/") && x.FullName.EndsWith(".xml")).Select(x =>
        {
            using var reader = new StreamReader(x.Open());
            return reader.ReadToEnd();
        }));
    }

    private static void BrokenLayout(string directory)
    {
        var path = Path.Combine(directory, "broken.xml");
        File.WriteAllText(path, "<bozuk");
        using var host = Host();
        Require(!GridLayoutFile.For(Tree(host), path).TryRestore(), "Bozuk düzen sessizce atlanmalı.");
    }

    private static void Cards()
    {
        EquipmentTreeItemDto[] rows = [new() { Id = 1, Code = "A", Name = "Pres", Location = "Hat" }, new() { Id = 2, Code = "B", Name = "Pompa", Location = "Hat" }];
        var next = new Dictionary<int, NextMaintenance> { [2] = new(2, "Plan", new DateOnly(2027, 1, 15), null, false) };
        using var host = Host();
        var cards = new EquipmentCards(_ => { });
        host.Controls.Add(cards);
        cards.SetItems(rows, next);
        cards.ForceInitialize();
        var loading = cards.LoadPhotosAsync(id => Task.FromResult<Image?>(id == 2 ? new Bitmap(10, 10) : null));
        Require(loading.IsCompletedSuccessfully, "Fotoğraf yüklemesi tamamlanmadı.");
        var data = (EquipmentCard[])cards.DataSource;
        Require(data[0].Photo is null && data[1].Photo is not null, "Fotoğraf yanlış karta eklendi.");
        Require(data[0].Maintenance == "Bakım planı yok" && data[1].Maintenance == "Sonraki bakım: 15.01.2027", "Kart bakım bilgisi hatalı.");
        // Yenileme sırasında biten eski yükleme yeni kartlara yazmamalı.
        var pending = new TaskCompletionSource<Image?>();
        var stale = cards.LoadPhotosAsync(_ => pending.Task);
        cards.SetItems(rows, next);
        pending.SetResult(new Bitmap(10, 10));
        while (!stale.IsCompleted) Application.DoEvents();
        Require(((EquipmentCard[])cards.DataSource).All(x => x.Photo is null), "Eski fotoğraf yüklemesi yeni listeye yazıldı.");
    }

    private static void MaintenanceLabels()
    {
        Require(UiLabels.Maintenance(new(1, "P", new DateOnly(2026, 12, 1), null, true)).Contains("vadesi geldi"), "Vadesi gelen bakım belirtilmeli.");
        Require(UiLabels.Maintenance(new(1, "P", null, 380m, false)) == "Bakıma kalan: 380 saat", "Kalan saat metni hatalı.");
        Require(UiLabels.Maintenance(new(1, "P", null, null, false)) == "Bakım sayacı girilmedi", "Eksik sayaç metni hatalı.");
    }

    private static void RoleMenus()
    {
        string[] Menu(UserRole role)
        {
            using var provider = LayoutPreview.Build(role);
            return provider.GetRequiredService<MainPresenter>().Modules.Select(x => x.Text).ToArray();
        }
        string[] common = ["Genel bakış", "İş emirleri", "Arızalar", "Ekipman", "Bakım takvimi", "Bakım planları"];
        Require(Menu(UserRole.Admin).Length == 12 && Menu(UserRole.Admin)[^1] == "Yönetim", "Yönetici bütün modülleri görmeli.");
        Require(Menu(UserRole.Supervisor).Length == 12 && Menu(UserRole.Supervisor)[^1] == "Denetim", "Sorumlu denetimi görmeli, kullanıcı yönetimini görmemeli.");
        Require(Menu(UserRole.Technician).SequenceEqual(common), "Teknisyen maliyet, analiz ve rapor görmemeli.");
        Require(Menu(UserRole.Operator).SequenceEqual(common.Concat(["Analiz", "Raporlar"])), "Operatör yalnızca okuma modüllerini görmeli.");
        using var technician = LayoutPreview.Build(UserRole.Technician);
        Require(!technician.GetRequiredService<EquipmentPresenter>().CanViewCost, "Teknisyen ekipman maliyetini görmemeli.");
    }

    private static void OrderActions()
    {
        OrderAction Allowed(UserRole role, WorkOrderStatus status, int? technician)
        {
            using var provider = LayoutPreview.Build(role);
            return provider.GetRequiredService<WorkOrderPresenter>().Allowed(new WorkOrderListItemDto { Id = 1, Status = status, AssignedTechnicianId = technician });
        }
        Require(Allowed(UserRole.Admin, WorkOrderStatus.Created, null) == (OrderAction.Assign | OrderAction.Cancel | OrderAction.Comment), "Yeni iş atanabilir ve iptal edilebilir olmalı.");
        Require(Allowed(UserRole.Technician, WorkOrderStatus.Assigned, 1) == (OrderAction.Start | OrderAction.Comment), "Teknisyen kendi işini başlatabilmeli.");
        Require(Allowed(UserRole.Technician, WorkOrderStatus.Assigned, 2) == OrderAction.None, "Teknisyen başkasının işinde işlem yapamamalı.");
        Require(Allowed(UserRole.Operator, WorkOrderStatus.InProgress, 1) == OrderAction.None, "Operatör iş emri yürütememeli.");
        Require(Allowed(UserRole.Supervisor, WorkOrderStatus.Closed, 1) == OrderAction.None, "Kapalı iş değiştirilememeli.");
        Require(MaintainIQ.UI.WorkOrderForm.NextWorkHour(new DateTime(2027, 1, 1, 18, 30, 0)) == new DateTime(2027, 1, 4, 8, 0, 0), "Cuma mesai sonrası pazartesi sabahı önerilmeli.");
        Require(MaintainIQ.UI.WorkOrderForm.NextWorkHour(new DateTime(2027, 1, 4, 5, 10, 0)) == new DateTime(2027, 1, 4, 8, 0, 0), "Mesai öncesi aynı gün 08.00 önerilmeli.");
    }

    private static void CalendarItems()
    {
        var start = new DateTimeOffset(new DateTime(2027, 1, 5, 9, 0, 0));
        WorkOrderListItemDto[] orders =
        [
            new() { Id = 1, Status = WorkOrderStatus.Assigned, AssignedTechnicianId = 3, PlannedStartAt = start, PlannedEndAt = start.AddHours(2), CreatedAt = start.AddDays(-1) },
            new() { Id = 2, Status = WorkOrderStatus.Created, CreatedAt = start }, new() { Id = 3, Status = WorkOrderStatus.InProgress, AssignedTechnicianId = 3, PlannedStartAt = start, PlannedEndAt = start.AddHours(1) },
            new() { Id = 4, Status = WorkOrderStatus.Cancelled, CreatedAt = start }
        ];
        MaintenancePlan[] plans =
        [
            new(1, "Takvim", 1, MaintenancePeriodUnit.Month, Priority.Normal, 30, new DateOnly(2027, 1, 15), start),
            new(1, "Saat", 100, MaintenancePeriodUnit.WorkingHour, Priority.Normal, 30, new DateOnly(2027, 1, 15), start)
        ];
        var items = CalendarItem.Build(orders, plans, new Dictionary<int, string> { [1] = "Pompa" }, true, true);
        Require(items.Count == 4, "İptal edilen iş ve saatlik plan takvimde görünmemeli.");
        Require(items[0] is { CanMove: true, AllDay: false, ResourceId: 3 }, "Atanmış iş teknisyen satırında ve taşınabilir olmalı.");
        Require(items[1] is { AllDay: true, ResourceId: CalendarItem.Unassigned }, "Planlanmamış iş atanmamış satırında olmalı.");
        Require(!items[2].CanMove, "Başlamış iş taşınamamalı.");
        Require(items[3] is { IsPlan: true, ResourceId: CalendarItem.Plans }, "Plan vadesi kendi satırında olmalı.");
        Require(CalendarItem.Build(orders, plans, new Dictionary<int, string>(), false, false).All(x => !x.CanMove), "Yetkisiz rol hiçbir kaydı taşıyamamalı.");
    }

    private static void ManagementValidation()
    {
        using var plan = new PlanEditor(null, []);
        plan.CreateControl();
        Require(!plan.Validation.Validate() && plan.Validation.GetInvalidControls().Count == 2, "Plan için ekipman ve ad zorunlu olmalı.");
        using var user = new UserEditor(null, []);
        user.CreateControl();
        Require(!user.Validation.Validate() && user.Validation.GetInvalidControls().Count == 5, "Kullanıcı adı, personel no, ad, soyad ve parola zorunlu olmalı.");
        using var edit = new UserEditor(new UserListItemDto { Id = 1, Username = "u", EmployeeNumber = "P", FirstName = "A", LastName = "B", Role = UserRole.Admin }, []);
        edit.CreateControl();
        Require(edit.Validation.Validate(), "Düzenlemede parola istenmemeli.");
    }

    private static void Reports(string directory)
    {
        using var provider = LayoutPreview.Build(UserRole.Admin);
        var presenter = provider.GetRequiredService<ReportPresenter>();
        var today = DateOnly.FromDateTime(DateTime.Today);
        using var table = presenter.BuildAsync(new(MaintainIQ.Services.Reporting.ReportKind.MonthlyCost, today, today)).GetAwaiter().GetResult();
        using var order = presenter.WorkOrderAsync(1).GetAwaiter().GetResult();
        foreach (var (report, name) in new[] { (table, "table"), (order, "order") })
        {
            report.CreateDocument();
            Require(report.Pages.Count == 1, name + " raporu tek sayfa olmalı, oluşan: " + report.Pages.Count);
            Exported(directory, name + ".pdf", file => report.ExportToPdf(file));
            Exported(directory, name + ".xlsx", file => report.ExportToXlsx(file));
        }
        Require(WorkbookText(Path.Combine(directory, "table.xlsx")).Contains("Aylık bakım maliyeti"), "Rapor başlığı Excel çıktısında yok.");
        Require(WorkbookText(Path.Combine(directory, "order.xlsx")).Contains("WO-ORNEK-001"), "İş emri numarası formda yok.");
        using var empty = new TableReport(new("Boş", "", [new("Kod")], [], ""));
        empty.CreateDocument();
        Require(empty.Pages.Count == 1, "Kayıt yokken de rapor açılmalı.");
    }

    private static void EmptyKpi()
    {
        var now = DateTimeOffset.Now;
        var cards = AnalysisForm.KpiCards(new(now, now, now, 0, 0, 0, null, 0, null, null, null, 0, 0, new(0, 0, 0), null, null, 0, "TRY"));
        Require(cards[0].Value == "Veri yok" && cards[1].Value == "Arızasız" && cards[2].Value == "Veri yok" && cards[3].Value == "Veri yok", "Veri yokken sıfır gösterilmemeli.");
    }

    private static void DashboardErrors()
    {
        using var provider = LayoutPreview.Build(UserRole.Admin);
        provider.GetRequiredService<MaintainIQ.Services.Analytics.IKpiService>()
            .GetDashboardAsync(default!, default, default).ReturnsForAnyArgs(Task.FromException<MaintainIQ.Services.Analytics.KpiDashboard>(new InvalidOperationException("deneme")));
        using var form = provider.GetRequiredService<DashboardForm>();
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-5000, -5000);
        form.Show();
        var until = Environment.TickCount64 + 5000;
        LabelControl Status() => form.Controls.OfType<LabelControl>().Single(x => x.Dock == DockStyle.Bottom);
        while (Environment.TickCount64 < until && !Status().Text.Contains("yüklenemedi")) { Application.DoEvents(); Thread.Sleep(5); }
        Require(Status().Text.StartsWith("1 bölüm yüklenemedi"), "Hatalı bölüm bildirilmedi: " + Status().Text);
        static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(x => All(x).Prepend(x));
        Require(All(form).OfType<ListGrid>().Any(x => x.View.DataRowCount > 0), "Diğer bölümler yüklenmeliydi.");
    }

    private static void Exported(string directory, string name, Action<string> save)
    {
        var file = Path.Combine(directory, name);
        save(file);
        Require(new FileInfo(file).Length > 0, name + " boş.");
    }

    private static Form Host()
    {
        var host = new XtraForm { Size = new Size(900, 500), ShowInTaskbar = false };
        host.CreateControl();
        return host;
    }
}
