using System.Text.Json;
using DevExpress.LookAndFeel;
using MaintainIQ.Data.Connection;
using MaintainIQ.Data.Repositories;
using MaintainIQ.Services.Authentication;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.WorkOrders;
using Microsoft.Extensions.DependencyInjection;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Qr;
using MaintainIQ.Services.Attachments;

namespace MaintainIQ.UI;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => UiErrors.Show(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => UiErrors.Log(e.ExceptionObject as Exception);
        UserLookAndFeel.Default.SetSkinStyle("Office 2019 Colorful");
        try
        {
            using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json")));
            var connectionString = config.RootElement.GetProperty("ConnectionStrings").GetProperty("MaintainIQ").GetString()!;
            var engine = config.RootElement.GetProperty("MaintenanceEngine");
            var services = new ServiceCollection();
            services.AddSingleton<IDbConnectionFactory>(new SqlConnectionFactory(connectionString));
            services.AddSingleton<IServiceDataSessionFactory, ServiceDataSessionFactory>();
            services.AddSingleton<ICurrentUserContext, CurrentUserContext>();
            services.AddSingleton<ICurrentUser>(s => s.GetRequiredService<ICurrentUserContext>());
            services.AddSingleton<IPermissionService, PermissionService>();
            services.AddSingleton<IClock, SystemClock>();
            services.AddSingleton<IPasswordHasher, PasswordHasher>();
            services.AddSingleton<IWorkOrderNumberGenerator, WorkOrderNumberGenerator>();
            services.AddSingleton<IAuthService, AuthService>();
            services.AddSingleton<InitialSetupStore>();
            services.AddSingleton<InitialSetupService>();
            services.AddSingleton<IMaintenancePlanService, MaintenancePlanService>();
            services.AddSingleton<IEquipmentService, EquipmentService>();
            services.AddSingleton<IFailureService, FailureService>();
            services.AddSingleton<IQrService, QrService>();
            services.AddSingleton(new AttachmentOptions { RootDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaintainIQ", "attachments") });
            services.AddSingleton<IAttachmentService, AttachmentService>();
            services.AddTransient<EquipmentPresenter>();
            services.AddTransient<EquipmentForm>();
            services.AddTransient<FailurePresenter>();
            services.AddTransient<FailureForm>();
            services.AddSingleton(new EngineSettings(engine.GetProperty("RunOnStartup").GetBoolean(),
                Math.Clamp(engine.GetProperty("TimerIntervalMinutes").GetInt32(), 1, 1440)));
            services.AddTransient<LoginPresenter>();
            services.AddTransient<LoginForm>();
            services.AddTransient<MainPresenter>();
            services.AddTransient<MainForm>();
            using var provider = services.BuildServiceProvider();
            using var login = provider.GetRequiredService<LoginForm>();
            if (login.ShowDialog() != DialogResult.OK) return;
            Application.Run(provider.GetRequiredService<MainForm>());
        }
        catch (Exception exception) { UiErrors.Show(exception); }
    }
}

internal sealed record EngineSettings(bool RunOnStartup, int TimerIntervalMinutes);
