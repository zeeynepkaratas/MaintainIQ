using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.ValueObjects;

namespace MaintainIQ.Data.Repositories;

public interface IEquipmentRepository : IRepository<Equipment>
{
    Task<IReadOnlyList<EquipmentTreeItemDto>> GetTreeAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EquipmentTreeItemDto>> GetDescendantsAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EquipmentTreeItemDto>> GetPathAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Equipment>> SearchAsync(string filter, CancellationToken cancellationToken = default);
    Task<bool> ExistsOpenWorkAsync(int id, CancellationToken cancellationToken = default);
    Task<Equipment?> GetByQrTokenAsync(string qrToken, CancellationToken cancellationToken = default);
}

public interface IWorkOrderRepository : IRepository<WorkOrder>
{
    Task<IReadOnlyList<WorkOrderListItemDto>> SearchAsync(WorkOrderFilter filter, CancellationToken cancellationToken = default);
    Task<WorkOrder?> GetWithPartsAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WorkOrder>> GetOpenForEquipmentAsync(int equipmentId, CancellationToken cancellationToken = default);
    Task<WorkOrderListItemDto?> GetListItemAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WorkOrderPartLineDto>> GetPartLinesAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WorkOrderHistoryDto>> GetHistoryAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WorkOrderCommentDto>> GetCommentsAsync(int id, CancellationToken cancellationToken = default);
    Task AddCommentAsync(int workOrderId, WorkOrderComment comment, CancellationToken cancellationToken = default);
    Task AddPartAsync(int workOrderId, WorkOrderPart part, CancellationToken cancellationToken = default);
    Task AddStatusHistoryAsync(int workOrderId, WorkOrderStatusHistoryEntry entry, CancellationToken cancellationToken = default);
    Task<bool> HasScheduleConflictAsync(
        int technicianId,
        DateRange plannedWindow,
        int? excludedWorkOrderId = null,
        CancellationToken cancellationToken = default);
    Task<bool> ExistsPreventiveOccurrenceAsync(int maintenancePlanId, DateOnly dueDate, CancellationToken cancellationToken = default);
}

public interface IFailureRepository : IRepository<Failure>
{
    Task<IReadOnlyList<FailureCauseOption>> GetCausesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FailureListItemDto>> GetListAsync(CancellationToken cancellationToken = default);
}

public interface ISparePartRepository : IRepository<SparePart>
{
    Task<SparePart?> GetForUpdateAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SparePart>> GetBelowMinimumAsync(CancellationToken cancellationToken = default);
}

public interface IStockMovementRepository : IRepository<StockMovement>;

public interface IMaintenancePlanRepository : IRepository<MaintenancePlan>
{
    Task<IReadOnlyList<MaintenancePlan>> GetDueAsync(DateOnly date, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MaintenancePlan>> GetForEquipmentAsync(int equipmentId, CancellationToken cancellationToken = default);
}

public interface ITechnicianRepository : IRepository<Technician>;

public interface IUserRepository : IRepository<UserAccount>
{
    Task<UserAccount?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserListItemDto>> GetListAsync(CancellationToken cancellationToken = default);
}

public interface IAttachmentRepository : IRepository<Attachment>
{
    Task<IReadOnlyList<Attachment>> GetForOwnerAsync(byte ownerType, int ownerId, CancellationToken cancellationToken = default);
}

public interface IAuditRepository : IRepository<AuditLog>
{
    Task<IReadOnlyList<AuditListItemDto>> SearchAsync(AuditFilter filter, CancellationToken cancellationToken = default);
}

public interface ISupplierRepository : IRepository<Supplier>;

public interface IPersonRepository
{
    Task<Person?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<bool> EmployeeNumberExistsAsync(string employeeNumber, CancellationToken cancellationToken = default);
    Task<int> AddAsync(Person person, CancellationToken cancellationToken = default);
    Task UpdateAsync(Person person, CancellationToken cancellationToken = default);
}

public interface IReportQueries
{
    Task<KpiFactSet> GetKpiFactsAsync(AnalyticsScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FailureParetoItemDto>> GetFailureParetoAsync(AnalyticsScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MonthlyFailureTrendDto>> GetMonthlyFailureTrendAsync(AnalyticsScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PartConsumptionDto>> GetTopPartConsumptionAsync(AnalyticsScope scope, DateTimeOffset from, DateTimeOffset to, int top, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EquipmentCostDto>> GetEquipmentCostsAsync(AnalyticsScope scope, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TechnicianWorkloadDto>> GetTechnicianWorkloadAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
    Task<int> GetCriticalStockCountAsync(CancellationToken cancellationToken = default);
    Task<AdvisorFactSet> GetAdvisorFactsAsync(AnalyticsScope scope, DateTimeOffset now, int lookbackDays, CancellationToken cancellationToken = default);
}
