using MaintainIQ.Data.Connection;
using MaintainIQ.Data.Repositories;
using MaintainIQ.Data.Transactions;
using MaintainIQ.Services.Authentication;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Security;

if (args is ["--setup-demo"] or ["--setup-demo-data"])
{
    // Explicit, local-only demo setup. Never run automatically on application startup.
    const string username = "maintainiq.demo";
    const string password = "Demo12345!";
    var connections = new SqlConnectionFactory("Server=.\\SQLEXPRESS;Database=MaintainIQ;Trusted_Connection=True;TrustServerCertificate=True");
    var store = new InitialSetupStore(connections);
    var hasher = new PasswordHasher();
    if (await store.IsRequiredAsync())
        await new InitialSetupService(store, hasher).CreateAdministratorAsync(username, password, password);
    else
    {
        await using var check = new UnitOfWork(connections);
        await check.BeginAsync();
        var existing = await new UserRepository(check).GetByUsernameAsync(username);
        if (existing is null || !hasher.Verify(password, existing.PasswordHash, existing.PasswordSalt))
            throw new InvalidOperationException("Existing accounts preserved. Demo setup requires an empty account table or the matching demo account.");
        await check.RollbackAsync();
    }
    var current = new CurrentUserContext();
    var auth = new AuthService(new ServiceDataSessionFactory(connections), current, hasher, new SystemClock());
    var user = await auth.LoginAsync(username, password);
    Console.WriteLine($"Local demo login verified: {user.Username} ({user.Role}).");
    if (args[0] == "--setup-demo-data")
    {
        var sessions = new ServiceDataSessionFactory(connections);
        var permissions = new PermissionService(current);
        var clock = new SystemClock();
        var equipment = new MaintainIQ.Services.Equipment.EquipmentService(sessions, current, permissions, clock);
        var failures = new MaintainIQ.Services.Failures.FailureService(sessions, current, permissions, clock,
            new MaintainIQ.Services.WorkOrders.WorkOrderNumberGenerator());
        var plans = new MaintainIQ.Services.Maintenance.MaintenancePlanService(sessions, current, permissions, clock,
            new MaintainIQ.Services.WorkOrders.WorkOrderNumberGenerator());
        async Task<int> EnsureEquipment(string code, string name, string location, int? parent)
        {
            var existing = (await equipment.SearchAsync(code)).FirstOrDefault(x => x.Code == code);
            return existing?.Id ?? await equipment.CreateAsync(new(code, name, location, parent));
        }
        var root = await EnsureEquipment("DMO-TESIS", "Merkez Üretim Tesisi", "Demo • Ana bina", null);
        var line = await EnsureEquipment("DMO-HAT-A", "Montaj Hattı A", "Demo • Üretim katı", root);
        var press = await EnsureEquipment("DMO-PRES-01", "Hidrolik Pres HP-01", "Demo • Hat A / İstasyon 01", line);
        var pump = await EnsureEquipment("DMO-POMPA-02", "Sirkülasyon Pompası SP-02", "Demo • Hat A / İstasyon 02", line);
        var cause = (await failures.GetCausesAsync()).First();
        var existingFailures = await failures.GetListAsync();
        if (!existingFailures.Any(x => x.EquipmentId == press && x.Description == "Demo: Hidrolik basınç dalgalanması"))
            await failures.ReportAsync(new(press, cause.Id, MaintainIQ.Domain.Enums.FailureSeverity.Medium, "Demo: Hidrolik basınç dalgalanması"));
        if (!existingFailures.Any(x => x.EquipmentId == pump && x.Description == "Demo: Pompa motorunda aşırı ısınma"))
        {
            var failureId = await failures.ReportAsync(new(pump, cause.Id, MaintainIQ.Domain.Enums.FailureSeverity.Critical,
                "Demo: Pompa motorunda aşırı ısınma"));
            await failures.AcknowledgeAsync(failureId);
            await failures.CreateWorkOrderAsync(failureId, MaintainIQ.Domain.Enums.Priority.High);
        }
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (!(await plans.GetForEquipmentAsync(press)).Any(x => x.Name == "Demo: Aylık hidrolik sistem kontrolü"))
            await plans.CreateAsync(new(press, "Demo: Aylık hidrolik sistem kontrolü", 1, MaintainIQ.Domain.Enums.MaintenancePeriodUnit.Month,
                MaintainIQ.Domain.Enums.Priority.Normal, 60, today));
        if (!(await plans.GetForEquipmentAsync(pump)).Any(x => x.Name == "Demo: 500 saat yağlama bakımı"))
            await plans.CreateAsync(new(pump, "Demo: 500 saat yağlama bakımı", 500, MaintainIQ.Domain.Enums.MaintenancePeriodUnit.WorkingHour,
                MaintainIQ.Domain.Enums.Priority.High, 45, today, 12400, 12500));
        Console.WriteLine("Additive DMO equipment, failure and maintenance-plan records are ready. Existing records were preserved.");
    }
    auth.Logout();
    return;
}

var connectionString = args.Length > 0
    ? args[0]
    : "Server=.\\SQLEXPRESS;Database=MaintainIQ;Trusted_Connection=True;TrustServerCertificate=True";

var factory = new SqlConnectionFactory(connectionString);
await using var unitOfWork = new UnitOfWork(factory);
await unitOfWork.BeginAsync();

var checks = new (string Name, Func<Task<int>> Count)[]
{
    ("Equipment", async () => (await new EquipmentRepository(unitOfWork).GetAllAsync()).Count),
    ("Failures", async () => (await new FailureRepository(unitOfWork).GetAllAsync()).Count),
    ("Work orders", async () => (await new WorkOrderRepository(unitOfWork).GetAllAsync()).Count),
    ("Spare parts", async () => (await new SparePartRepository(unitOfWork).GetAllAsync()).Count),
    ("Stock movements", async () => (await new StockMovementRepository(unitOfWork).GetAllAsync()).Count),
    ("Maintenance plans", async () => (await new MaintenancePlanRepository(unitOfWork).GetAllAsync()).Count),
    ("Technicians", async () => (await new TechnicianRepository(unitOfWork).GetAllAsync()).Count),
    ("Users", async () => (await new UserRepository(unitOfWork).GetAllAsync()).Count),
    ("Attachments", async () => (await new AttachmentRepository(unitOfWork).GetAllAsync()).Count),
    ("Audit records", async () => (await new AuditRepository(unitOfWork).GetAllAsync()).Count),
};

Console.WriteLine("MaintainIQ repository smoke check");
foreach (var check in checks)
{
    Console.WriteLine($"{check.Name,-20}: {await check.Count(),5}");
}

Console.WriteLine($"{"Equipment tree",-20}: {(await new EquipmentRepository(unitOfWork).GetTreeAsync()).Count,5}");
await unitOfWork.RollbackAsync();
Console.WriteLine("Smoke check completed successfully.");
