using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Security;

namespace MaintainIQ.UI;

internal sealed class MainPresenter(IMaintenancePlanService plans, ICurrentUser user, IPermissionService permissions,
    MaintainIQ.Services.Authentication.IAuthService auth, MaintainIQ.Services.Qr.IQrService qr)
{
    private readonly SemaphoreSlim _runLock = new(1, 1);
    public string SessionTitle => $"{user.Username} • {UiLabels.Role(user.Role)}";
    public IReadOnlyList<ModuleLink> Modules => ModuleLink.For(permissions);
    public bool CanManagePlans => permissions.HasPermission(Permission.ManageMaintenancePlan);
    public Task ChangePasswordAsync(string current, string replacement) => auth.ChangePasswordAsync(current, replacement);
    public async Task<int> FindByQrAsync(string scannedText) => (await qr.ResolveAsync(scannedText)).Id;
    public void SignOut() => auth.Logout();

    public async Task<PlanGenerationResult?> RunEngineAsync(CancellationToken cancellationToken)
    {
        if (!await _runLock.WaitAsync(0, cancellationToken)) return null;
        try { return await plans.GenerateDueWorkOrdersAsync(DateTimeOffset.Now, cancellationToken); }
        finally { _runLock.Release(); }
    }
}
