using Dapper;
using MaintainIQ.Data.Persistence.Rows;
using MaintainIQ.Data.Transactions;
using MaintainIQ.Domain.Entities;

namespace MaintainIQ.Data.Repositories;

public sealed class SupplierRepository : Repository<Supplier>, ISupplierRepository
{
    private const string Select = "SELECT Id, Code, Name, Contact, IsActive, CreatedAt, UpdatedAt, RowVersion FROM dbo.Supplier";
    private readonly InternalCrudReader<Supplier, SupplierRow> _reader;

    public SupplierRepository(IUnitOfWork unitOfWork) : base(unitOfWork) => _reader = new(
        unitOfWork,
        row => Supplier.Rehydrate(row.Id, row.Code, row.Name, row.Contact, row.IsActive, row.CreatedAt, row.UpdatedAt, row.RowVersion),
        Select + " WHERE Id = @Id;",
        Select + " ORDER BY Name;");

    public override Task<Supplier?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        _reader.GetByIdAsync(id, cancellationToken);

    public override Task<IReadOnlyList<Supplier>> GetAllAsync(CancellationToken cancellationToken = default) =>
        _reader.GetAllAsync(cancellationToken);

    public override Task<int> AddAsync(Supplier entity, CancellationToken cancellationToken = default) =>
        UnitOfWork.Connection.ExecuteScalarAsync<int>(Command("""
            INSERT dbo.Supplier (Code, Name, Contact, IsActive, CreatedAt, UpdatedAt)
            OUTPUT INSERTED.Id VALUES (@Code, @Name, @Contact, @IsActive, @CreatedAt, @UpdatedAt);
            """, entity, cancellationToken));

    public override async Task UpdateAsync(Supplier entity, CancellationToken cancellationToken = default) =>
        EnsureUpdated(await UnitOfWork.Connection.ExecuteAsync(Command("""
            UPDATE dbo.Supplier SET Name = @Name, Contact = @Contact, IsActive = @IsActive, UpdatedAt = @UpdatedAt
            WHERE Id = @Id AND RowVersion = @RowVersion;
            """, entity, cancellationToken)).ConfigureAwait(false), nameof(Supplier));

    // Tedarikçi parçalara bağlı olabilir; silme yerine pasifleştirilir.
    public override async Task DeleteAsync(Supplier entity, CancellationToken cancellationToken = default) =>
        EnsureUpdated(await UnitOfWork.Connection.ExecuteAsync(Command(
            "UPDATE dbo.Supplier SET IsActive = 0, UpdatedAt = @UpdatedAt WHERE Id = @Id AND RowVersion = @RowVersion;",
            entity, cancellationToken)).ConfigureAwait(false), nameof(Supplier));
}
