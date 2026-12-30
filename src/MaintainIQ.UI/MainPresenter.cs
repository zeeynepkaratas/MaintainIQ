using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Security;

namespace MaintainIQ.UI;

internal sealed class MainPresenter(IMaintenancePlanService plans, ICurrentUser user, IPermissionService permissions,
    MaintainIQ.Services.Equipment.IEquipmentService equipment)
{
    private readonly SemaphoreSlim _runLock = new(1, 1);
    public string SessionTitle => $"{user.Username} • {user.Role switch
    {
        MaintainIQ.Domain.Enums.UserRole.Admin => "Yönetici", MaintainIQ.Domain.Enums.UserRole.Supervisor => "Sorumlu",
        MaintainIQ.Domain.Enums.UserRole.Technician => "Teknisyen", _ => "Operatör"
    }}";
    public bool CanManagePlans => permissions.HasPermission(Permission.ManageMaintenancePlan);
    public async Task<IReadOnlyDictionary<int, string>> EquipmentNamesAsync() =>
        (await equipment.GetTreeAsync()).ToDictionary(x => x.Id, x => x.Name);
    public Task<IReadOnlyList<MaintainIQ.Domain.Entities.MaintenancePlan>> GetPlansAsync(CancellationToken cancellationToken) =>
        plans.GetAllAsync(cancellationToken);

    public async Task<PlanGenerationResult?> RunEngineAsync(CancellationToken cancellationToken)
    {
        if (!await _runLock.WaitAsync(0, cancellationToken)) return null;
        try { return await plans.GenerateDueWorkOrdersAsync(DateTimeOffset.Now, cancellationToken); }
        finally { _runLock.Release(); }
    }
}
