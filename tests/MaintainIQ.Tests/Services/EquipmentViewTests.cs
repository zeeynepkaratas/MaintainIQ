using MaintainIQ.Data.ReadModels;
using MaintainIQ.Data.Repositories;
using MaintainIQ.Data.Transactions;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Services.Analytics;
using MaintainIQ.Services.Common;
using MaintainIQ.Services.Equipment;
using MaintainIQ.Services.Maintenance;
using MaintainIQ.Services.Persistence;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.WorkOrders;
using NSubstitute;

namespace MaintainIQ.Tests.Services;

/// <summary>Faz 8 ekipman ekranının beslendiği servis davranışları (SQL gerektirmez).</summary>
public sealed class EquipmentViewTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 31);

    private static readonly EquipmentTreeItemDto[] Tree =
    [
        new() { Id = 1 },
        new() { Id = 2, ParentId = 1 },
        new() { Id = 3, ParentId = 2 },
        new() { Id = 4 },
    ];

    [Theory]
    [InlineData(2, 4, true)]
    [InlineData(2, null, true)]
    [InlineData(3, 1, true)]
    [InlineData(2, 1, false)] // zaten bu üst ekipmanda
    [InlineData(1, null, false)] // zaten kökte
    [InlineData(2, 2, false)] // kendisi
    [InlineData(1, 3, false)] // torunu
    [InlineData(2, 99, false)] // bilinmeyen hedef
    [InlineData(99, 1, false)] // bilinmeyen ekipman
    public void CanMove_RejectsCyclesUnknownNodesAndUnchangedParent(int equipmentId, int? parentId, bool expected) =>
        Assert.Equal(expected, EquipmentHierarchy.CanMove(Tree, equipmentId, parentId));

    [Fact]
    public void IsAllowedParent_CorruptCycleInSource_ReturnsInsteadOfLooping()
    {
        EquipmentTreeItemDto[] corrupt = [new() { Id = 1 }, new() { Id = 2, ParentId = 3 }, new() { Id = 3, ParentId = 2 }];

        Assert.False(EquipmentHierarchy.IsAllowedParent(corrupt, 1, 2));
    }

    [Fact]
    public void NextMaintenance_PicksDuePlanThenEarliestAndSkipsInactive()
    {
        var inactive = Plan(1, "Pasif", Today.AddDays(1));
        inactive.Deactivate();
        var result = NextMaintenance.ByEquipment(
        [
            inactive, Plan(1, "Geç", Today.AddDays(30)), Plan(1, "Erken", Today.AddDays(5)),
            Plan(2, "Bugün", Today), HourPlan(2, 100m, 600m),
        ], Today);

        Assert.Equal("Erken", result[1].PlanName);
        Assert.False(result[1].IsDue);
        Assert.Equal("Bugün", result[2].PlanName);
        Assert.True(result[2].IsDue);
        Assert.False(result.ContainsKey(3));
    }

    [Fact]
    public void NextMaintenance_HourPlan_ReportsRemainingHoursWithoutCalendarDate()
    {
        var next = NextMaintenance.ByEquipment([HourPlan(7, 120m, 500m)], Today)[7];

        Assert.Null(next.DueDate);
        Assert.Equal(380m, next.RemainingHours);
        Assert.False(next.IsDue);
    }

    [Fact]
    public async Task GetForEquipmentAsync_ReadsEveryPageForOnlyThatEquipment()
    {
        var orders = Substitute.For<IWorkOrderRepository>();
        orders.SearchAsync(Arg.Any<WorkOrderFilter>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var filter = (WorkOrderFilter)call[0];
            var count = filter.Page == 1 ? filter.PageSize : 3;
            return Enumerable.Range(1, count).Select(_ => new WorkOrderListItemDto()).ToArray();
        });

        var result = await WorkOrders(orders, SignedIn()).GetForEquipmentAsync(20);

        Assert.Equal(203, result.Count);
        await orders.Received(2).SearchAsync(Arg.Is<WorkOrderFilter>(f => f.EquipmentId == 20), Arg.Any<CancellationToken>());
        await orders.DidNotReceive().SearchAsync(Arg.Is<WorkOrderFilter>(f => f.EquipmentId != 20), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetForEquipmentAsync_WithoutSession_IsDenied()
    {
        var orders = Substitute.For<IWorkOrderRepository>();

        await Assert.ThrowsAsync<PermissionDeniedException>(
            () => WorkOrders(orders, new CurrentUserContext()).GetForEquipmentAsync(20));
        await orders.DidNotReceive().SearchAsync(Arg.Any<WorkOrderFilter>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetEquipmentCostAsync_UsesSingleEquipmentScopeAndLaborRate()
    {
        var reports = Substitute.For<IReportQueries>();
        var from = Now.AddYears(-1);
        reports.GetEquipmentCostsAsync(AnalyticsScope.Single(5), from, Now, Arg.Any<CancellationToken>()).Returns(
            [new EquipmentCostDto { EquipmentId = 5, Code = "P-1", Name = "Pompa", PartsCost = 250m, LaborMinutes = 90, ClosedWorkOrders = 2 }]);

        var cost = await Kpi(reports, SignedIn()).GetEquipmentCostAsync(5, from, Now);

        Assert.Equal(new EquipmentCostItem(5, "P-1", "Pompa", 2, 250m, 600m, 850m), cost);
    }

    [Fact]
    public async Task GetEquipmentCostAsync_RejectsInvalidPeriodMissingEquipmentAndMissingPermission()
    {
        var reports = Substitute.For<IReportQueries>();
        reports.GetEquipmentCostsAsync(Arg.Any<AnalyticsScope>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<EquipmentCostDto>());

        await Assert.ThrowsAsync<DomainValidationException>(() => Kpi(reports, SignedIn()).GetEquipmentCostAsync(5, Now, Now));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Kpi(reports, SignedIn()).GetEquipmentCostAsync(5, Now.AddDays(-1), Now));
        await Assert.ThrowsAsync<PermissionDeniedException>(
            () => Kpi(reports, new CurrentUserContext()).GetEquipmentCostAsync(5, Now.AddDays(-1), Now));
    }

    private static MaintenancePlan Plan(int equipmentId, string name, DateOnly due) =>
        new(equipmentId, name, 1, MaintenancePeriodUnit.Month, Priority.Normal, 30, due, Now);

    private static MaintenancePlan HourPlan(int equipmentId, decimal current, decimal due)
    {
        var plan = new MaintenancePlan(equipmentId, "Saatlik", 500, MaintenancePeriodUnit.WorkingHour, Priority.Normal, 30, Today, Now);
        plan.ConfigureOperatingHours(current, due);
        return plan;
    }

    private static CurrentUserContext SignedIn()
    {
        var user = new CurrentUserContext();
        user.SignIn(1, 7, "operator", UserRole.Operator);
        return user;
    }

    private static WorkOrderService WorkOrders(IWorkOrderRepository orders, CurrentUserContext user)
    {
        var session = Substitute.For<IServiceDataSession>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        session.UnitOfWork.Returns(unitOfWork);
        session.WorkOrders.Returns(orders);
        var factory = Substitute.For<IServiceDataSessionFactory>();
        factory.Create().Returns(session);
        return new WorkOrderService(factory, user, new PermissionService(user), new FixedClock());
    }

    private static KpiService Kpi(IReportQueries reports, CurrentUserContext user) =>
        new(reports, new PermissionService(user), new FixedClock(), new KpiOptions { HourlyLaborRate = 400m });

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
    }
}
