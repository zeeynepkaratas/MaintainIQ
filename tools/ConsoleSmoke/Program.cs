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
    const string username = DemoSetup.AdminUsername;
    const string password = "Demo12345!";
    var connections = new SqlConnectionFactory("Server=.\\SQLEXPRESS;Database=MaintainIQ;Trusted_Connection=True;TrustServerCertificate=True");
    var store = new InitialSetupStore(connections);
    var hasher = new PasswordHasher();
    if (await store.IsRequiredAsync())
        await new InitialSetupService(store, hasher).CreateAdministratorAsync(username, password, password);
    else
    {
        if (!await MatchesAsync(username))
            throw new InvalidOperationException("Existing accounts preserved. Demo setup requires an empty account table or the matching demo account.");
    }
    var current = new CurrentUserContext();
    var auth = new AuthService(new ServiceDataSessionFactory(connections), current, hasher, new SystemClock());
    var user = await auth.LoginAsync(username, password);
    Console.WriteLine($"Local demo login verified: {user.Username} ({user.Role}).");
    var setup = new DemoSetup(new ServiceDataSessionFactory(connections), hasher, user, DateTimeOffset.Now);
    await setup.EnsureAccountsAsync(password);
    foreach (var account in new[] { username, DemoSetup.SupervisorUsername, DemoSetup.TechnicianUsername, DemoSetup.OperatorUsername })
        Console.WriteLine(await MatchesAsync(account)
            ? $"Demo account ready: {account}"
            : $"WARNING: {account} exists with a different password or is inactive; it was not changed.");
    if (args[0] == "--setup-demo-data")
    {
        await setup.EnsureDataAsync();
        Console.WriteLine("Demo plant, stock, plans, six-month history and today's open work are ready. Existing records were preserved.");
    }
    auth.Logout();
    return;

    async Task<bool> MatchesAsync(string name)
    {
        await using var check = new UnitOfWork(connections);
        await check.BeginAsync();
        var existing = await new UserRepository(check).GetByUsernameAsync(name);
        await check.RollbackAsync();
        return existing is { IsActive: true } && hasher.Verify(password, existing.PasswordHash, existing.PasswordSalt);
    }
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
