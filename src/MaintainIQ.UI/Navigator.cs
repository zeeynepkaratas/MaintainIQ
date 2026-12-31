using MaintainIQ.Services.Security;

namespace MaintainIQ.UI;

/// <summary>Belirli bir kayda odaklanabilen modül.</summary>
internal interface IRecordModule
{
    Task ShowRecordAsync(int id);
}

/// <summary>Modüllerin ana pencereyi tanımadan birbirini açmasını sağlar.</summary>
internal sealed class Navigator
{
    internal Func<Type, ModuleForm?>? Handler { get; set; }

    public void Open<T>(int? recordId = null) where T : ModuleForm
    {
        var form = Handler?.Invoke(typeof(T));
        if (recordId is int id && form is IRecordModule module) _ = module.ShowRecordAsync(id);
    }

    /// <summary>Modülü açar ve yeni kayıt penceresini gösterir.</summary>
    public void Create<T>() where T : ModuleForm => Handler?.Invoke(typeof(T))?.RequestNewRecord();
}

internal sealed record ModuleLink(string Group, string Text, string Icon, Type Form)
{
    /// <summary>Menüde yalnızca rolün kullanabildiği modüller yer alır; servisler yetkiyi ayrıca denetler.</summary>
    public static IReadOnlyList<ModuleLink> For(IPermissionService permissions)
    {
        List<ModuleLink> links =
        [
            new("OPERASYON", "Genel bakış", "overview", typeof(DashboardForm)),
            new("OPERASYON", "İş emirleri", "workorder", typeof(WorkOrderForm)),
            new("OPERASYON", "Arızalar", "failure", typeof(FailureForm)),
            new("OPERASYON", "Ekipman", "equipment", typeof(EquipmentForm)),
            new("PLANLAMA", "Bakım takvimi", "calendar", typeof(CalendarForm)),
            new("PLANLAMA", "Bakım planları", "plan", typeof(MaintenancePlanForm))
        ];
        void Add(Permission permission, string group, string text, string icon, Type form)
        {
            if (permissions.HasPermission(permission)) links.Add(new(group, text, icon, form));
        }
        Add(Permission.AssignWorkOrder, "PLANLAMA", "Teknisyenler", "people", typeof(TechnicianForm));
        Add(Permission.ManageInventory, "PLANLAMA", "Yedek parça", "stock", typeof(InventoryForm));
        Add(Permission.ViewPlantAnalytics, "ANALİZ", "Analiz", "chart", typeof(AnalysisForm));
        Add(Permission.ViewPlantAnalytics, "ANALİZ", "Raporlar", "report", typeof(ReportForm));
        Add(Permission.ManageAdvisor, "ANALİZ", "Advisor", "advisor", typeof(AdvisorForm));
        Add(Permission.ViewAudit, "SİSTEM", permissions.HasPermission(Permission.ManageUsers) ? "Yönetim" : "Denetim", "admin", typeof(AdminForm));
        return links;
    }
}
