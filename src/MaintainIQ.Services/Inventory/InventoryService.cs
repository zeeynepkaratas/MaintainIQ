using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Domain.ValueObjects;
using MaintainIQ.Services.Auditing;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Security;

namespace MaintainIQ.Services.Inventory;

public sealed record SparePartCommand(string Code, string Name, decimal MinimumStock, int? SupplierId, Money UnitCost);

public sealed record SupplierCommand(string Code, string Name, string? Contact, bool IsActive = true);

/// <summary>İş emrine parça eklemek için maliyetsiz liste.</summary>
public sealed record PartOption(int Id, string Code, string Name, decimal StockQuantity);

public interface IInventoryService
{
    Task<IReadOnlyList<SparePart>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PartOption>> GetOptionsAsync(CancellationToken cancellationToken = default);
    Task<int> CreatePartAsync(SparePartCommand command, CancellationToken cancellationToken = default);
    Task UpdatePartAsync(int id, string name, decimal minimumStock, int? supplierId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Supplier>> GetSuppliersAsync(CancellationToken cancellationToken = default);
    Task<int> CreateSupplierAsync(SupplierCommand command, CancellationToken cancellationToken = default);
    Task UpdateSupplierAsync(int id, SupplierCommand command, CancellationToken cancellationToken = default);
    Task ReceiveAsync(int sparePartId, decimal quantity, Money unitCost, CancellationToken cancellationToken = default);
    Task AdjustAsync(int sparePartId, decimal newQuantity, string reason, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SparePart>> GetBelowMinimumAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StockMovement>> GetMovementsAsync(CancellationToken cancellationToken = default);
}

public sealed class InventoryService(
    IServiceDataSessionFactory sessionFactory,
    ICurrentUser currentUser,
    IPermissionService permissions,
    IClock clock) : IInventoryService
{
    private readonly AuditWriter _audit = new(currentUser);

    public Task<IReadOnlyList<SparePart>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        return ServiceTransaction.RunAsync(
            sessionFactory, session => session.SpareParts.GetAllAsync(cancellationToken), cancellationToken);
    }

    public Task<IReadOnlyList<PartOption>> GetOptionsAsync(CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ExecuteOwnWorkOrder);
        return ServiceTransaction.RunAsync<IReadOnlyList<PartOption>>(sessionFactory, async session =>
            (await session.SpareParts.GetAllAsync(cancellationToken).ConfigureAwait(false))
                .Select(part => new PartOption(part.Id, part.Code, part.Name, part.StockQuantity)).ToArray(),
            cancellationToken);
    }

    /// <summary>Yeni parça sıfır stokla açılır; ilk miktar stok girişi hareketiyle eklenir (BR-16).</summary>
    public Task<int> CreatePartAsync(SparePartCommand command, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        return ServiceTransaction.RunAsync(sessionFactory, async session =>
        {
            var now = clock.UtcNow;
            var part = new SparePart(command.Code, command.Name, 0, command.MinimumStock, command.UnitCost, now, command.SupplierId);
            if ((await session.SpareParts.GetAllAsync(cancellationToken).ConfigureAwait(false)).Any(x => x.Code == part.Code))
            {
                throw new DomainValidationException($"{part.Code} kodlu parça zaten var.");
            }

            var id = await session.SpareParts.AddAsync(part, cancellationToken).ConfigureAwait(false);
            await _audit.WriteAsync(session, nameof(SparePart), id.ToString(), "Created", null,
                new { part.Code, part.Name, part.MinimumStock, part.SupplierId, UnitCost = part.UnitCost.Amount },
                now, cancellationToken).ConfigureAwait(false);
            return id;
        }, cancellationToken);
    }

    public Task UpdatePartAsync(
        int id, string name, decimal minimumStock, int? supplierId, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        return ServiceTransaction.RunAsync(sessionFactory, async session =>
        {
            var part = await session.SpareParts.GetForUpdateAsync(id, cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException(nameof(SparePart), id);
            var before = new { part.Name, part.MinimumStock, part.SupplierId };
            var now = clock.UtcNow;
            part.UpdateDetails(name, minimumStock, supplierId, now);
            await session.SpareParts.UpdateAsync(part, cancellationToken).ConfigureAwait(false);
            await _audit.WriteAsync(session, nameof(SparePart), id.ToString(), "Updated", before,
                new { part.Name, part.MinimumStock, part.SupplierId }, now, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task<IReadOnlyList<Supplier>> GetSuppliersAsync(CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        return ServiceTransaction.RunAsync(
            sessionFactory, session => session.Suppliers.GetAllAsync(cancellationToken), cancellationToken);
    }

    public Task<int> CreateSupplierAsync(SupplierCommand command, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        return ServiceTransaction.RunAsync(sessionFactory, async session =>
        {
            var now = clock.UtcNow;
            var supplier = new Supplier(command.Code, command.Name, now, command.Contact);
            if ((await session.Suppliers.GetAllAsync(cancellationToken).ConfigureAwait(false)).Any(x => x.Code == supplier.Code))
            {
                throw new DomainValidationException($"{supplier.Code} kodlu tedarikçi zaten var.");
            }

            var id = await session.Suppliers.AddAsync(supplier, cancellationToken).ConfigureAwait(false);
            await _audit.WriteAsync(session, nameof(Supplier), id.ToString(), "Created", null,
                new { supplier.Code, supplier.Name, supplier.Contact }, now, cancellationToken).ConfigureAwait(false);
            return id;
        }, cancellationToken);
    }

    public Task UpdateSupplierAsync(int id, SupplierCommand command, CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        return ServiceTransaction.RunAsync(sessionFactory, async session =>
        {
            var supplier = await session.Suppliers.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException(nameof(Supplier), id);
            var before = new { supplier.Name, supplier.Contact, supplier.IsActive };
            var now = clock.UtcNow;
            supplier.Update(command.Name, command.Contact, command.IsActive, now);
            await session.Suppliers.UpdateAsync(supplier, cancellationToken).ConfigureAwait(false);
            await _audit.WriteAsync(session, nameof(Supplier), id.ToString(), "Updated", before,
                new { supplier.Name, supplier.Contact, supplier.IsActive }, now, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);
    }

    public Task ReceiveAsync(
        int sparePartId,
        decimal quantity,
        Money unitCost,
        CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        return ChangeStockAsync(sparePartId, "Received", async (session, part, now) =>
        {
            var oldQuantity = part.StockQuantity;
            part.Receive(quantity, unitCost);
            part.MarkUpdated(now);
            await session.SpareParts.UpdateAsync(part, cancellationToken).ConfigureAwait(false);
            await session.StockMovements.AddAsync(new StockMovement(
                part.Id, StockMovementType.Receipt, quantity, part.StockQuantity,
                unitCost, now, "Stok girişi"), cancellationToken).ConfigureAwait(false);
            return new { OldQuantity = oldQuantity, part.StockQuantity, UnitCost = unitCost.Amount };
        }, cancellationToken);
    }

    public Task AdjustAsync(
        int sparePartId,
        decimal newQuantity,
        string reason,
        CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        return ChangeStockAsync(sparePartId, "Adjusted", async (session, part, now) =>
        {
            var oldQuantity = part.StockQuantity;
            part.Adjust(newQuantity, reason);
            part.MarkUpdated(now);
            await session.SpareParts.UpdateAsync(part, cancellationToken).ConfigureAwait(false);
            var delta = Math.Abs(newQuantity - oldQuantity);
            if (delta > 0)
            {
                await session.StockMovements.AddAsync(new StockMovement(
                    part.Id, StockMovementType.Adjustment, delta, part.StockQuantity,
                    part.UnitCost, now, reason), cancellationToken).ConfigureAwait(false);
            }

            return new { OldQuantity = oldQuantity, part.StockQuantity, Reason = reason };
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<SparePart>> GetBelowMinimumAsync(CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        await using var session = sessionFactory.Create();
        await session.UnitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
        var result = await session.SpareParts.GetBelowMinimumAsync(cancellationToken).ConfigureAwait(false);
        await session.UnitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<IReadOnlyList<StockMovement>> GetMovementsAsync(CancellationToken cancellationToken = default)
    {
        permissions.Ensure(Permission.ManageInventory);
        await using var session = sessionFactory.Create();
        await session.UnitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
        var result = await session.StockMovements.GetAllAsync(cancellationToken).ConfigureAwait(false);
        await session.UnitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    private async Task ChangeStockAsync(
        int sparePartId,
        string action,
        Func<IServiceDataSession, SparePart, DateTimeOffset, Task<object>> change,
        CancellationToken cancellationToken)
    {
        await using var session = sessionFactory.Create();
        await session.UnitOfWork.BeginAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var part = await session.SpareParts.GetForUpdateAsync(sparePartId, cancellationToken).ConfigureAwait(false)
                ?? throw new EntityNotFoundException(nameof(SparePart), sparePartId);
            var now = clock.UtcNow;
            var oldValues = new { part.StockQuantity, UnitCost = part.UnitCost.Amount };
            var newValues = await change(session, part, now).ConfigureAwait(false);
            await _audit.WriteAsync(
                session, nameof(SparePart), part.Id.ToString(), action,
                oldValues, newValues, now, cancellationToken).ConfigureAwait(false);
            await session.UnitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await session.UnitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }
}
