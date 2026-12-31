using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Security;

namespace MaintainIQ.Services.Auditing;

public interface IAuditQueryService
{
    Task<IReadOnlyList<AuditListItemDto>> SearchAsync(AuditFilter filter, CancellationToken cancellationToken = default);
}

/// <summary>Salt okunur değişiklik geçmişi (UC-22).</summary>
public sealed class AuditQueryService(
    IServiceDataSessionFactory sessionFactory,
    IPermissionService permissions) : IAuditQueryService
{
    public Task<IReadOnlyList<AuditListItemDto>> SearchAsync(AuditFilter filter, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ViewAudit);
        if (filter.To <= filter.From)
        {
            throw new DomainValidationException("Başlangıç tarihi bitiş tarihinden sonra olamaz.");
        }

        return ServiceTransaction.RunAsync(
            sessionFactory, session => session.Audit.SearchAsync(filter, cancellationToken), cancellationToken);
    }
}
