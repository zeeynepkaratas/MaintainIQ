using Dapper;
using MaintainIQ.Data.Persistence.Mappers;
using MaintainIQ.Data.Persistence.Rows;
using MaintainIQ.Data.Transactions;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Data.ReadModels;

namespace MaintainIQ.Data.Repositories;

public sealed class FailureRepository : Repository<Failure>, IFailureRepository
{
    public async Task<IReadOnlyList<FailureCauseOption>> GetCausesAsync(CancellationToken cancellationToken = default) =>
        (await UnitOfWork.Connection.QueryAsync<FailureCauseOption>(Command(
            "SELECT Id, Code, Name FROM dbo.FailureCause WHERE IsActive=1 ORDER BY Name;", null, cancellationToken))).ToArray();

    public async Task<IReadOnlyList<FailureListItemDto>> GetListAsync(CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT f.Id,f.EquipmentId,e.Name AS EquipmentName,c.Name AS CauseName,
                CONCAT(p.FirstName,N' ',p.LastName) AS ReportedBy,f.Severity,f.Status,f.Description,f.ReportedAt,
                wo.Number AS WorkOrderNumber
            FROM dbo.Failure f
            INNER JOIN dbo.Equipment e ON e.Id=f.EquipmentId
            INNER JOIN dbo.FailureCause c ON c.Id=f.CauseId
            INNER JOIN dbo.Person p ON p.Id=f.ReportedByPersonId
            OUTER APPLY (SELECT TOP(1) w.Number FROM dbo.WorkOrder w WHERE w.FailureId=f.Id ORDER BY w.Id DESC) wo
            ORDER BY f.ReportedAt DESC,f.Id DESC;
            """;
        return (await UnitOfWork.Connection.QueryAsync<FailureListItemDto>(Command(sql, null, cancellationToken))).ToArray();
    }
    private const string ById = """
        SELECT Id, EquipmentId, CauseId, Severity, Status, Description, ReportedByPersonId,
               ReportedAt, ResolvedAt, CreatedAt, UpdatedAt, RowVersion
        FROM dbo.Failure WHERE Id = @Id;
        """;
    private const string All = """
        SELECT Id, EquipmentId, CauseId, Severity, Status, Description, ReportedByPersonId,
               ReportedAt, ResolvedAt, CreatedAt, UpdatedAt, RowVersion
        FROM dbo.Failure ORDER BY ReportedAt DESC;
        """;
    private readonly InternalCrudReader<Failure, FailureRow> _reader;

    public FailureRepository(IUnitOfWork unitOfWork) : base(unitOfWork) =>
        _reader = new(unitOfWork, EntityMappers.ToDomain, ById, All);

    public override Task<Failure?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _reader.GetByIdAsync(id, cancellationToken);
    public override Task<IReadOnlyList<Failure>> GetAllAsync(CancellationToken cancellationToken = default) =>
        _reader.GetAllAsync(cancellationToken);

    public override Task<int> AddAsync(Failure entity, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT dbo.Failure
                (EquipmentId, CauseId, Severity, Status, Description, ReportedByPersonId,
                 ReportedAt, ResolvedAt, CreatedAt, UpdatedAt)
            OUTPUT INSERTED.Id
            VALUES (@EquipmentId, @CauseId, @Severity, @Status, @Description, @ReportedByPersonId,
                    @ReportedAt, @ResolvedAt, @CreatedAt, @UpdatedAt);
            """;
        return UnitOfWork.Connection.ExecuteScalarAsync<int>(Command(sql, Params(entity), cancellationToken));
    }

    public override async Task UpdateAsync(Failure entity, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.Failure SET Severity=@Severity, Status=@Status, Description=@Description,
                ResolvedAt=@ResolvedAt, UpdatedAt=@UpdatedAt
            WHERE Id=@Id AND RowVersion=@RowVersion;
            """;
        EnsureUpdated(await UnitOfWork.Connection.ExecuteAsync(Command(sql, Params(entity), cancellationToken)).ConfigureAwait(false), nameof(Failure));
    }

    public override async Task DeleteAsync(Failure entity, CancellationToken cancellationToken = default)
    {
        const string sql = "DELETE dbo.Failure WHERE Id=@Id AND RowVersion=@RowVersion;";
        EnsureUpdated(await UnitOfWork.Connection.ExecuteAsync(Command(sql, new { entity.Id, entity.RowVersion }, cancellationToken)).ConfigureAwait(false), nameof(Failure));
    }

    private static object Params(Failure x) => new
    {
        x.Id, x.EquipmentId, x.CauseId, Severity=(byte)x.Severity, Status=(byte)x.Status,
        x.Description, x.ReportedByPersonId, x.ReportedAt, x.ResolvedAt,
        x.CreatedAt, x.UpdatedAt, x.RowVersion,
    };
}
