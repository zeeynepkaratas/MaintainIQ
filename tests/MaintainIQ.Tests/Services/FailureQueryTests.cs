using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.WorkOrders;
using NSubstitute;

namespace MaintainIQ.Tests.Services;

public sealed class FailureQueryTests
{
    [Fact]
    public async Task SearchLoadsSubtreeAndReturnsFilteredRowsInOneTransaction()
    {
        var f=new ServiceFixture();
        f.Failures.GetListAsync(Arg.Any<CancellationToken>()).Returns(new[]
        {
            new FailureListItemDto {Id=11,EquipmentId=2},
            new FailureListItemDto {Id=12,EquipmentId=3}
        });
        f.Equipment.GetTreeAsync(Arg.Any<CancellationToken>()).Returns(new[]
        {
            new EquipmentTreeItemDto {Id=1},new EquipmentTreeItemDto {Id=2,ParentId=1},new EquipmentTreeItemDto {Id=3}
        });
        var service=new FailureService(f.Factory,f.CurrentUser,f.Permissions,f.Clock,new WorkOrderNumberGenerator());
        Assert.Equal(11,Assert.Single(await service.SearchAsync(new(EquipmentId:1))).Id);
        await f.UnitOfWork.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }
    [Fact]
    public async Task QueriesReturnReferenceDataAndJoinedListThroughTransaction()
    {
        var f = new ServiceFixture();
        var causes = new[] { new FailureCauseOption(1, "MECH", "Mekanik") };
        var rows = new[] { new FailureListItemDto { Id = 7, EquipmentName = "Pompa", WorkOrderNumber = "WO-7" } };
        f.Failures.GetCausesAsync(Arg.Any<CancellationToken>()).Returns(causes);
        f.Failures.GetListAsync(Arg.Any<CancellationToken>()).Returns(rows);
        var service = new FailureService(f.Factory, f.CurrentUser, f.Permissions, f.Clock, new WorkOrderNumberGenerator());
        Assert.Same(causes, await service.GetCausesAsync());
        Assert.Same(rows, await service.GetListAsync());
        await f.UnitOfWork.Received(2).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnonymousQueriesAreRejectedBeforeOpeningSession()
    {
        var f = new ServiceFixture();
        f.CurrentUser.SignOut();
        var service = new FailureService(f.Factory, f.CurrentUser, f.Permissions, f.Clock, new WorkOrderNumberGenerator());
        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.GetListAsync());
        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.GetCausesAsync());
        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.SearchAsync(new()));
        f.Factory.DidNotReceive().Create();
    }
}
