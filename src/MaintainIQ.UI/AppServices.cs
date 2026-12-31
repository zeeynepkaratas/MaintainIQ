using System.Text.Json;
using System.Text.Json.Serialization;
using MaintainIQ.Data.Connection;
using MaintainIQ.Data.Repositories;
using MaintainIQ.Services.Advisor;
using MaintainIQ.Services.Analytics;
using MaintainIQ.Services.Attachments;
using MaintainIQ.Services.Auditing;
using MaintainIQ.Services.Authentication;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Inventory;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Qr;
using MaintainIQ.Services.Reporting;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.Technicians;
using MaintainIQ.Services.Users;
using MaintainIQ.Services.WorkOrders;
using Microsoft.Extensions.DependencyInjection;

namespace MaintainIQ.UI;

/// <summary>Bağımlılık kayıtları. Uygulama ve elle test aracı aynı kaydı kullanır.</summary>
internal static class AppServices
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    public static IServiceCollection AddApplication(this IServiceCollection services, JsonElement config)
    {
        T Section<T>(string name) where T : new() =>
            config.TryGetProperty(name, out var value) ? value.Deserialize<T>(Json) ?? new T() : new T();
        var engine = config.GetProperty("MaintenanceEngine");
        services.AddSingleton<IDbConnectionFactory>(new SqlConnectionFactory(config.GetProperty("ConnectionStrings").GetProperty("MaintainIQ").GetString()!));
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
        services.AddSingleton<IWorkOrderService, WorkOrderService>();
        services.AddSingleton<IInventoryService, InventoryService>();
        services.AddSingleton<ITechnicianService, TechnicianService>();
        services.AddSingleton<IUserManagementService, UserManagementService>();
        services.AddSingleton<IAuditQueryService, AuditQueryService>();
        services.AddSingleton<IReportQueries, ReportQueries>();
        services.AddSingleton(Section<KpiOptions>("Kpi"));
        services.AddSingleton<IKpiService, KpiService>();
        services.AddSingleton<IReportService, ReportService>();
        services.AddSingleton(Section<AdvisorOptions>("Advisor"));
        services.AddSingleton<RuleBasedAdvisor>();
        services.AddSingleton(s => AdvisorFactory.Create(s.GetRequiredService<AdvisorOptions>(), s.GetRequiredService<RuleBasedAdvisor>()));
        services.AddSingleton(s => s.GetRequiredService<AdvisorSelection>().Advisor);
        services.AddSingleton<IRecommendationService, RecommendationService>();
        services.AddSingleton<IQrService, QrService>();
        services.AddSingleton(new AttachmentOptions { RootDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaintainIQ", "attachments") });
        services.AddSingleton<IAttachmentService, AttachmentService>();
        services.AddSingleton(new EngineSettings(engine.GetProperty("RunOnStartup").GetBoolean(),
            Math.Clamp(engine.GetProperty("TimerIntervalMinutes").GetInt32(), 1, 1440)));
        return services;
    }

    public static IServiceCollection AddScreens(this IServiceCollection services)
    {
        // Motor kilidi ve gezinme bütün ekranlarda ortaktır.
        services.AddSingleton<MainPresenter>();
        services.AddSingleton<Navigator>();
        foreach (var type in new[]
        {
            typeof(LoginPresenter), typeof(LoginForm), typeof(MainForm), typeof(DashboardPresenter), typeof(DashboardForm),
            typeof(EquipmentPresenter), typeof(EquipmentForm), typeof(FailurePresenter), typeof(FailureForm),
            typeof(WorkOrderPresenter), typeof(WorkOrderForm), typeof(PlanPresenter), typeof(MaintenancePlanForm), typeof(CalendarForm),
            typeof(InventoryPresenter), typeof(InventoryForm), typeof(TechnicianPresenter), typeof(TechnicianForm),
            typeof(AnalysisPresenter), typeof(AnalysisForm), typeof(ReportPresenter), typeof(ReportForm),
            typeof(AdvisorPresenter), typeof(AdvisorForm), typeof(AdminPresenter), typeof(AdminForm)
        }) services.AddTransient(type);
        return services;
    }
}
