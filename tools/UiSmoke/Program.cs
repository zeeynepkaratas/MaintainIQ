using MaintainIQ.Data.Connection;
using MaintainIQ.Services.Authentication;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.WorkOrders;
using MaintainIQ.UI;
using Microsoft.Extensions.DependencyInjection;
using MaintainIQ.Services.Qr;
using MaintainIQ.Services.Attachments;

// Local manual QA host. Uses real demo authentication, never modifies credentials,
// and is not an entry point or an automatic-login mode of the shipped application.
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        try { Run(args); }
        catch(Exception exception)
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"UiSmoke.error.log"),exception.ToString());
            Console.Error.WriteLine(exception.GetType().Name+": "+exception.Message);
            Environment.ExitCode=1;
        }
    }

    private static void Run(string[] args)
    {
        if (args is ["--export-value-check"])
        {
            ExportCheck.CheckValues();
            return;
        }
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        if (args is ["--export-check", var outputPath])
        {
            ExportCheck.Run(outputPath);
            return;
        }
        if(args is ["--layout-only"])
        {
            LayoutPreview.Run();
            return;
        }
        var user = new CurrentUserContext();
        var connections = new SqlConnectionFactory("Server=.\\SQLEXPRESS;Database=MaintainIQ;Trusted_Connection=True;TrustServerCertificate=True");
        var sessions = new ServiceDataSessionFactory(connections);
        var permissions = new PermissionService(user);
        var clock = new SystemClock();
        var numbers = new WorkOrderNumberGenerator();
        var auth = new AuthService(sessions, user, new PasswordHasher(), clock);
        auth.LoginAsync("maintainiq.demo", "Demo12345!").GetAwaiter().GetResult();
        var equipment = new EquipmentService(sessions, user, permissions, clock);
        var failures = new FailureService(sessions, user, permissions, clock, numbers);
        var services = new ServiceCollection();
        services.AddSingleton<ICurrentUser>(user);
        services.AddSingleton<IPermissionService>(permissions);
        services.AddSingleton<IEquipmentService>(equipment);
        services.AddSingleton<IFailureService>(failures);
        services.AddSingleton<IMaintenancePlanService>(new MaintenancePlanService(sessions, user, permissions, clock, numbers));
        services.AddSingleton<IQrService>(new QrService(sessions, user, permissions, clock));
        services.AddSingleton<IAttachmentService>(new AttachmentService(sessions, user, permissions, clock,
            new AttachmentOptions { RootDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaintainIQ", "attachments") }));
        services.AddSingleton(new EngineSettings(false, 60));
        services.AddTransient<MainPresenter>();
        services.AddTransient<EquipmentPresenter>();
        services.AddTransient<FailurePresenter>();
        services.AddTransient<EquipmentForm>();
        services.AddTransient<FailureForm>();
        services.AddTransient<MainForm>();
        using var provider = services.BuildServiceProvider();
        Application.Run(provider.GetRequiredService<MainForm>());
        auth.Logout();
    }
}
