using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Domain.ValueObjects;
using MaintainIQ.Services.Authentication;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Inventory;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.Technicians;
using MaintainIQ.Services.Users;
using MaintainIQ.Services.WorkOrders;

/// <summary>
/// Sunum verisi: altı aylık ilişkili bakım geçmişi ve bugünün açık işleri. Kayıtlar gerçek servislerle,
/// iş kuralları ve denetim kaydı atlanmadan oluşturulur; yalnızca saat geriye alınır.
/// Tekrar çalıştırılabilir: var olan kayıt değişmez, yarım kalan kurulum kaldığı adımdan sürer.
/// </summary>
internal sealed class DemoSetup
{
    public const string AdminUsername = "maintainiq.demo";
    public const string SupervisorUsername = "demo.sorumlu";
    public const string TechnicianUsername = "demo.teknisyen";
    public const string OperatorUsername = "demo.operator";
    private const int HistoryDays = 185;

    private readonly CurrentUserContext _user = new();
    private readonly DemoClock _clock = new();
    private readonly AuthenticatedUser _admin;
    private readonly DateTimeOffset _setupTime;
    private readonly EquipmentService _equipment;
    private readonly FailureService _failures;
    private readonly WorkOrderService _orders;
    private readonly MaintenancePlanService _plans;
    private readonly InventoryService _inventory;
    private readonly TechnicianService _technicians;
    private readonly UserManagementService _users;
    private readonly List<(DateTimeOffset At, Func<Task> Run)> _events = [];
    private readonly Dictionary<string, int> _equipmentIds = [];
    private readonly Dictionary<string, int> _partIds = [];
    private readonly Dictionary<string, int> _technicianIds = [];
    private Dictionary<string, AuthenticatedUser> _accounts = [];
    private IReadOnlyList<FailureCauseOption> _causes = [];
    private DateTimeOffset _now;

    public DemoSetup(IServiceDataSessionFactory sessions, IPasswordHasher hasher, AuthenticatedUser admin, DateTimeOffset now)
    {
        _admin = admin;
        _setupTime = now;
        _clock.UtcNow = now;
        SignIn(admin);
        var permissions = new PermissionService(_user);
        var numbers = new WorkOrderNumberGenerator();
        _equipment = new(sessions, _user, permissions, _clock);
        _failures = new(sessions, _user, permissions, _clock, numbers);
        _orders = new(sessions, _user, permissions, _clock);
        _plans = new(sessions, _user, permissions, _clock, numbers);
        _inventory = new(sessions, _user, permissions, _clock);
        _technicians = new(sessions, _user, permissions, _clock);
        _users = new(sessions, _user, permissions, hasher, _clock);
    }

    /// <summary>Dört rolün hesaplarını hazırlar. Var olan hesabın parolası değiştirilmez.</summary>
    public async Task EnsureAccountsAsync(string password)
    {
        SignIn(_admin);
        _clock.UtcNow = _setupTime;
        var existing = await _users.GetListAsync();
        async Task Ensure(string username, UserRole role, string number, string first, string last, string? specialty)
        {
            if (existing.All(x => x.Username != username))
                await _users.CreateAsync(new(username, password, role, number, first, last, specialty, null));
        }
        await Ensure(SupervisorUsername, UserRole.Supervisor, "DEMO-S01", "Zehra", "Arslan", null);
        await Ensure(TechnicianUsername, UserRole.Technician, "DEMO-T01", "Mert", "Aydın", "Hidrolik");
        await Ensure(OperatorUsername, UserRole.Operator, "DEMO-O01", "Burak", "Şahin", null);
        _accounts = (await _users.GetListAsync()).ToDictionary(x => x.Username, x => new AuthenticatedUser(x.Id, x.PersonId, x.Username, x.Role), StringComparer.OrdinalIgnoreCase);
    }

    public async Task EnsureDataAsync()
    {
        // İlk kurulumun günü tesis kaydından okunur; tekrar çalıştırma aynı zaman çizgisini kullanır.
        SignIn(_admin);
        var plant = (await _equipment.SearchAsync("DEMO-TESIS")).FirstOrDefault(x => x.Code == "DEMO-TESIS");
        _now = plant is null ? _setupTime : plant.CreatedAt.AddDays(HistoryDays).ToLocalTime();
        _clock.UtcNow = _now.AddDays(-HistoryDays);
        _causes = await _failures.GetCausesAsync();
        await EnsureEquipmentAsync();
        await EnsureTechniciansAsync();
        await EnsureStockAsync();
        await EnsurePlansAsync();
        BuildHistory();
        BuildToday();
        foreach (var (at, run) in _events.OrderBy(x => x.At))
        {
            _clock.UtcNow = at;
            await run();
        }
        SignIn(_admin);
        _clock.UtcNow = _setupTime;
    }

    private async Task EnsureEquipmentAsync()
    {
        async Task Add(string code, string name, string location, string? parent)
        {
            var found = (await _equipment.SearchAsync(code)).FirstOrDefault(x => x.Code == code);
            _equipmentIds[code] = found?.Id ?? await _equipment.CreateAsync(new(code, name, location, parent is null ? null : _equipmentIds[parent]));
        }
        await Add("DEMO-TESIS", "Ege Üretim Tesisi", "Ana bina", null);
        await Add("DEMO-HAT-A", "Montaj Hattı A", "Üretim katı", "DEMO-TESIS");
        await Add("DEMO-PRES-01", "Hidrolik Pres HP-01", "Hat A / İstasyon 01", "DEMO-HAT-A");
        await Add("DEMO-POMPA-01", "Sirkülasyon Pompası SP-01", "Hat A / İstasyon 02", "DEMO-HAT-A");
        await Add("DEMO-KONV-01", "Konveyör KB-01", "Hat A / Sevk ucu", "DEMO-HAT-A");
        await Add("DEMO-HAT-B", "Talaşlı İmalat Hattı B", "Üretim katı", "DEMO-TESIS");
        await Add("DEMO-CNC-01", "CNC Dik İşlem DM-01", "Hat B / İstasyon 01", "DEMO-HAT-B");
        await Add("DEMO-TORNA-01", "CNC Torna LT-01", "Hat B / İstasyon 02", "DEMO-HAT-B");
        await Add("DEMO-ENERJI", "Enerji Merkezi", "Ek bina", "DEMO-TESIS");
        await Add("DEMO-KOMP-01", "Vidalı Kompresör VK-01", "Enerji merkezi", "DEMO-ENERJI");
        async Task Profile(string code, int warrantyDays)
        {
            var item = (await _equipment.SearchAsync(code)).First(x => x.Code == code);
            if (item is { IsCritical: false, WarrantyEndDate: null })
                await _equipment.SetReliabilityProfileAsync(item.Id, true, DateOnly.FromDateTime(_now.Date.AddDays(warrantyDays)));
        }
        await Profile("DEMO-CNC-01", 420);
        await Profile("DEMO-KOMP-01", 21);
    }

    private async Task EnsureTechniciansAsync()
    {
        var existing = await _technicians.GetAllAsync();
        async Task Add(string number, string first, string last, string specialty) =>
            _technicianIds[number] = existing.FirstOrDefault(x => x.EmployeeNumber == number)?.Id ?? await _technicians.CreateAsync(new(number, first, last, specialty));
        _technicianIds["DEMO-T01"] = _accounts[TechnicianUsername].PersonId;
        await Add("DEMO-T02", "Elif", "Kaya", "Elektrik ve otomasyon");
        await Add("DEMO-T03", "Can", "Demir", "Mekanik");
    }

    private async Task EnsureStockAsync()
    {
        var suppliers = await _inventory.GetSuppliersAsync();
        async Task<int> Supplier(string code, string name, string contact) =>
            suppliers.FirstOrDefault(x => x.Code == code)?.Id ?? await _inventory.CreateSupplierAsync(new(code, name, contact));
        var bearings = await Supplier("DEMO-TED-01", "Ege Rulman Ticaret", "Satış masası");
        var hydraulics = await Supplier("DEMO-TED-02", "Marmara Hidrolik", "Servis masası");
        var parts = await _inventory.GetAllAsync();
        async Task Part(string code, string name, decimal minimum, int supplier, decimal cost, params (int DaysAgo, decimal Quantity, decimal Cost)[] receipts)
        {
            var id = parts.FirstOrDefault(x => x.Code == code)?.Id ?? await _inventory.CreatePartAsync(new(code, name, minimum, supplier, new Money(cost)));
            _partIds[code] = id;
            for (var i = 0; i < receipts.Length; i++)
            {
                var (index, receipt) = (i, receipts[i]);
                On(-receipt.DaysAgo, 8, SupervisorUsername, async () =>
                {
                    var done = (await _inventory.GetMovementsAsync()).Count(x => x.SparePartId == id && x.Type == StockMovementType.Receipt);
                    if (done == index) await _inventory.ReceiveAsync(id, receipt.Quantity, new Money(receipt.Cost));
                });
            }
        }
        await Part("DEMO-RLM-6205", "Rulman 6205-2RS", 6, bearings, 165, (180, 12, 165), (75, 3, 185));
        await Part("DEMO-YAG-46", "Hidrolik yağ ISO 46 (litre)", 40, hydraulics, 135, (180, 120, 135), (60, 60, 148));
        await Part("DEMO-FLT-10", "Hidrolik filtre 10 µ", 4, hydraulics, 860, (180, 8, 860), (50, 2, 940));
        await Part("DEMO-KEC-35", "Mil keçesi 35x52", 5, hydraulics, 120, (180, 14, 120));
        await Part("DEMO-KYS-A68", "V kayışı A68", 4, bearings, 210, (180, 10, 210));
        await Part("DEMO-SNS-PT", "Basınç sensörü 0-250 bar", 2, hydraulics, 2450, (170, 4, 2450));
    }

    private async Task EnsurePlansAsync()
    {
        var existing = await _plans.GetAllAsync();
        async Task Add(string code, string name, int value, MaintenancePeriodUnit unit, Priority priority, int minutes, int firstDueDay, decimal hours = 0, decimal? dueHours = null)
        {
            if (!existing.Any(x => x.EquipmentId == _equipmentIds[code] && x.Name == name))
                await _plans.CreateAsync(new(_equipmentIds[code], name, value, unit, priority, minutes, Day(firstDueDay), hours, dueHours));
        }
        await Add("DEMO-PRES-01", "Aylık hidrolik sistem kontrolü", 1, MaintenancePeriodUnit.Month, Priority.Normal, 90, -170);
        await Add("DEMO-KOMP-01", "Filtre ve yağ bakımı", 1, MaintenancePeriodUnit.Month, Priority.Normal, 60, -160);
        await Add("DEMO-CNC-01", "Geometri ve titreşim ölçümü", 2, MaintenancePeriodUnit.Month, Priority.High, 120, -150);
        await Add("DEMO-KONV-01", "Kayış gerginlik kontrolü", 1, MaintenancePeriodUnit.Month, Priority.Low, 45, 6);
        await Add("DEMO-POMPA-01", "500 saat yağlama bakımı", 500, MaintenancePeriodUnit.WorkingHour, Priority.High, 45, 0, 12_400, 12_900);
    }

    private void BuildHistory()
    {
        // Planlı bakım: motor vadede iş emrini üretir, teknisyen aynı gün tamamlar. Bir kontrol bilerek geç bitirilir.
        Preventive("DEMO-PRES-01", "Aylık hidrolik sistem kontrolü", -170, 1, "DEMO-T01", 85, ("DEMO-YAG-46", 6m));
        Preventive("DEMO-KOMP-01", "Filtre ve yağ bakımı", -160, 1, "DEMO-T03", 60, ("DEMO-FLT-10", 1m), lateOccurrence: 2);
        Preventive("DEMO-CNC-01", "Geometri ve titreşim ölçümü", -150, 2, "DEMO-T02", 115, null);

        // Tamamlanmış arızalar. Pompa ve CNC kayıtları Advisor kurallarını gerçek veriyle tetikler.
        Repair(-178, "DEMO-KONV-01", "MECHANICAL", FailureSeverity.Medium, "Konveyör kayışı kayıyor", "DEMO-T03", 3, ("DEMO-KYS-A68", 1));
        Repair(-166, "DEMO-PRES-01", "HYDRAULIC", FailureSeverity.High, "Ana silindirde yağ kaçağı", "DEMO-T01", 4, ("DEMO-KEC-35", 2), ("DEMO-YAG-46", 12));
        Repair(-152, "DEMO-TORNA-01", "ELECTRICAL", FailureSeverity.Medium, "Soğutma pompası sigortası atıyor", "DEMO-T02", 2);
        Repair(-139, "DEMO-POMPA-01", "MECHANICAL", FailureSeverity.High, "Pompada rulman sesi", "DEMO-T03", 4, ("DEMO-RLM-6205", 2));
        Repair(-128, "DEMO-KOMP-01", "ELECTRONIC", FailureSeverity.Medium, "Basınç göstergesi hatalı okuyor", "DEMO-T02", 2, ("DEMO-SNS-PT", 1));
        Repair(-111, "DEMO-CNC-01", "MECHANICAL", FailureSeverity.Critical, "İş mili ısınıyor ve duruyor", "DEMO-T03", 11, ("DEMO-RLM-6205", 2));
        Repair(-97, "DEMO-PRES-01", "HYDRAULIC", FailureSeverity.Medium, "Basınç hedefe geç ulaşıyor", "DEMO-T01", 3, ("DEMO-FLT-10", 1));
        Repair(-83, "DEMO-POMPA-01", "MECHANICAL", FailureSeverity.High, "Pompa titreşimi yükseldi", "DEMO-T03", 5, ("DEMO-RLM-6205", 2), ("DEMO-KEC-35", 1));
        Repair(-69, "DEMO-KONV-01", "OPERATOR", FailureSeverity.Low, "Acil durdurma basılı kaldı", "DEMO-T02", 1);
        Repair(-55, "DEMO-TORNA-01", "ELECTRONIC", FailureSeverity.High, "Eksen sürücü alarmı", "DEMO-T02", 6);
        Repair(-43, "DEMO-CNC-01", "MECHANICAL", FailureSeverity.High, "Takım değiştirici takılıyor", "DEMO-T03", 10, ("DEMO-RLM-6205", 1));
        Repair(-31, "DEMO-POMPA-01", "MECHANICAL", FailureSeverity.Medium, "Kaplin boşluğu arttı", "DEMO-T01", 3, ("DEMO-RLM-6205", 2));
        Repair(-18, "DEMO-PRES-01", "ELECTRICAL", FailureSeverity.Medium, "Işık bariyeri aralıklı hata veriyor", "DEMO-T02", 2);
        Repair(-9, "DEMO-POMPA-01", "MECHANICAL", FailureSeverity.High, "Rulman bölgesi aşırı ısınıyor", "DEMO-T03", 4, ("DEMO-RLM-6205", 3));
    }

    // Sunumda canlı gösterilecek açık işler; iş akışının her durumundan en az bir örnek vardır.
    private void BuildToday()
    {
        var pump = Report(_now.AddHours(-26), "DEMO-POMPA-01", "ELECTRICAL", FailureSeverity.Critical, "Pompa motoru termik atıyor");
        Order(_now.AddHours(-25), pump, Priority.Critical);
        Assign(_now.AddHours(-24), pump, "DEMO-T01", _now.AddHours(-3), 6);
        Start(_now.AddHours(-3), pump, "DEMO-T01");
        Comment(_now.AddHours(-2), pump, "DEMO-T01", "Sargı direnci ölçüldü; fan kapağı tıkalı.");

        var spindle = Report(_now.AddDays(-3), "DEMO-CNC-01", "MECHANICAL", FailureSeverity.High, "İş milinde titreşim sınırın üzerinde");
        Order(_now.AddDays(-3).AddHours(1), spindle, Priority.High);
        Assign(_now.AddDays(-3).AddHours(2), spindle, "DEMO-T03", _now.AddDays(-2), 8);
        Start(_now.AddDays(-2), spindle, "DEMO-T03");
        Transition(_now.AddDays(-2).AddHours(3), spindle, 2, "DEMO-T03", async id =>
        {
            await AddPartsAsync(id, [("DEMO-RLM-6205", 4)]);
            await _orders.RequestPartsAsync(id, "Dört rulman gerekiyor, stok yetersiz.");
        });

        // Atanmamış iş: takvimde sürükleyerek veya “Ata” ile gösterilir.
        var pressure = Report(_now.AddDays(-1).AddHours(-3), "DEMO-PRES-01", "HYDRAULIC", FailureSeverity.High, "Pres basıncı dalgalanıyor");
        Order(_now.AddDays(-1), pressure, Priority.High);

        var belt = Report(_now.AddDays(-2).AddHours(-2), "DEMO-KONV-01", "MECHANICAL", FailureSeverity.Medium, "Konveyör tamburu sesli çalışıyor");
        Order(_now.AddDays(-2), belt, Priority.Normal);
        Assign(_now.AddDays(-2).AddHours(1), belt, "DEMO-T01", new DateTimeOffset(_now.Date.AddDays(1).AddHours(10), _now.Offset), 2);

        var door = Report(_now.AddDays(-4), "DEMO-TORNA-01", "ELECTRICAL", FailureSeverity.Medium, "Kapı güvenlik anahtarı temassızlık yapıyor");
        Order(_now.AddDays(-4).AddHours(1), door, Priority.Normal);
        Assign(_now.AddDays(-4).AddHours(2), door, "DEMO-T02", _now.AddDays(-1).AddHours(-4), 2);
        Start(_now.AddDays(-1).AddHours(-4), door, "DEMO-T02");
        Complete(_now.AddDays(-1).AddHours(-2), door, "DEMO-T02", 95);

        // İş emri açılmamış yeni bildirim: arızadan iş emrine geçiş canlı gösterilir.
        Report(_now.AddMinutes(-40), "DEMO-KOMP-01", "PNEUMATIC", FailureSeverity.High, "Kompresör boşta basınç kaybediyor");
    }

    private void Preventive(string code, string name, int firstDay, int months, string technician, int minutes, (string Code, decimal Quantity)? part, int? lateOccurrence = null)
    {
        var first = Day(firstDay);
        for (var i = 0; first.AddMonths(i * months) is var due && due < Day(-7); i++)
        {
            var morning = new DateTimeOffset(due.ToDateTime(new TimeOnly(7, 0)), _now.Offset);
            var story = new Story(name, () => FindPreventiveAsync(code, name, due));
            _events.Add((morning, async () =>
            {
                if (await story.Find() is not null) return;
                SignIn(_admin);
                await _plans.GenerateDueWorkOrdersAsync(morning);
            }));
            var work = i == lateOccurrence ? morning.AddDays(6) : morning;
            Assign(morning.AddMinutes(30), story, technician, work.AddHours(1), 3);
            Start(work.AddHours(1), story, technician);
            Complete(work.AddHours(1).AddMinutes(minutes), story, technician, minutes, part is { } used ? [used] : []);
            Close(work.AddHours(8), story);
        }
    }

    private void Repair(int day, string code, string cause, FailureSeverity severity, string text, string technician, int hours, params (string Code, decimal Quantity)[] parts)
    {
        var at = new DateTimeOffset(Day(day).ToDateTime(new TimeOnly(8, 20)), _now.Offset);
        var order = Report(at, code, cause, severity, text);
        Order(at.AddMinutes(25), order, (Priority)(int)severity);
        Assign(at.AddMinutes(40), order, technician, at.AddHours(1), hours);
        Start(at.AddHours(1), order, technician);
        Complete(at.AddHours(1 + hours), order, technician, hours * 50, parts);
        Close(at.AddHours(2 + hours), order);
        On(at.AddHours(2 + hours).AddMinutes(5), SupervisorUsername, async () =>
        {
            if (await FailureAsync(text) is { Status: not FailureStatus.Resolved } failure) await _failures.ResolveAsync(failure.Id);
        });
    }

    private Story Report(DateTimeOffset at, string code, string cause, FailureSeverity severity, string text)
    {
        On(at, OperatorUsername, async () =>
        {
            if (await FailureAsync(text) is null)
                await _failures.ReportAsync(new(_equipmentIds[code], _causes.First(x => x.Code == cause).Id, severity, text));
        });
        return new(text, async () => (await FailureAsync(text))?.WorkOrderNumber is { } number
            ? (await _orders.GetForEquipmentAsync(_equipmentIds[code])).FirstOrDefault(x => x.Number == number)?.Id : null);
    }

    private void Order(DateTimeOffset at, Story story, Priority priority)
    {
        On(at, SupervisorUsername, async () =>
        {
            if (await FailureAsync(story.Text) is not { WorkOrderNumber: null } failure) return;
            if (failure.Status == FailureStatus.Open) await _failures.AcknowledgeAsync(failure.Id);
            await _failures.CreateWorkOrderAsync(failure.Id, priority);
        });
    }

    private void Assign(DateTimeOffset at, Story story, string technician, DateTimeOffset start, int hours) =>
        Transition(at, story, 0, null, id => _orders.AssignAsync(id, _technicianIds[technician], new DateRange(start, start.AddHours(hours)), true));

    private void Start(DateTimeOffset at, Story story, string technician) => Transition(at, story, 1, technician, id => _orders.StartAsync(id));

    private void Complete(DateTimeOffset at, Story story, string technician, int minutes, params (string Code, decimal Quantity)[] parts) =>
        Transition(at, story, 2, technician, async id =>
        {
            await AddPartsAsync(id, parts);
            await _orders.CompleteAsync(id, minutes);
        });

    private void Close(DateTimeOffset at, Story story) => Transition(at, story, 3, null, id => _orders.CloseAsync(id));

    private void Comment(DateTimeOffset at, Story story, string technician, string text) => On(at, Actor(technician), async () =>
    {
        if (await story.Find() is int id && (await _orders.GetDetailAsync(id)).Comments.All(x => x.Text != text)) await _orders.AddCommentAsync(id, text);
    });

    /// <summary>Adım yalnızca iş emrinin geçmişinde sırası geldiyse çalışır; kullanıcının ilerlettiği kayda dokunulmaz.</summary>
    private void Transition(DateTimeOffset at, Story story, int step, string? technician, Func<int, Task> run) =>
        On(at, technician is null ? SupervisorUsername : Actor(technician), async () =>
        {
            if (await story.Find() is int id && (await _orders.GetDetailAsync(id)).History.Count == step) await run(id);
        });

    private async Task AddPartsAsync(int order, (string Code, decimal Quantity)[] parts)
    {
        var used = (await _orders.GetDetailAsync(order)).Parts;
        foreach (var (code, quantity) in parts)
            if (used.All(x => x.SparePartId != _partIds[code])) await _orders.AddPartAsync(order, _partIds[code], quantity);
    }

    private async Task<FailureListItemDto?> FailureAsync(string text) =>
        (await _failures.GetListAsync()).FirstOrDefault(x => x.Description == text && _equipmentIds.ContainsValue(x.EquipmentId));

    private async Task<int?> FindPreventiveAsync(string code, string plan, DateOnly due) =>
        (await _orders.GetForEquipmentAsync(_equipmentIds[code])).FirstOrDefault(x =>
            x.IsPreventive && x.DueDate is { } date && DateOnly.FromDateTime(date) == due && x.Description.StartsWith(plan, StringComparison.Ordinal))?.Id;

    // Hesabı olmayan teknisyenin işini, yetki matrisine uygun olarak sorumlu kaydeder.
    private static string Actor(string technician) => technician == "DEMO-T01" ? TechnicianUsername : SupervisorUsername;
    private DateOnly Day(int offset) => DateOnly.FromDateTime(_now.Date.AddDays(offset));
    private void On(int day, int hour, string username, Func<Task> run) => On(new DateTimeOffset(_now.Date.AddDays(day).AddHours(hour), _now.Offset), username, run);
    private void On(DateTimeOffset at, string username, Func<Task> run) => _events.Add((at, async () => { SignIn(_accounts[username]); await run(); }));
    private void SignIn(AuthenticatedUser user) => _user.SignIn(user.UserAccountId, user.PersonId, user.Username, user.Role);

    /// <summary>Senaryodaki bir iş: arıza açıklaması veya plan adı ve bağlı iş emrini bulma yolu.</summary>
    private sealed record Story(string Text, Func<Task<int?>> Find);

    private sealed class DemoClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; }
    }
}
