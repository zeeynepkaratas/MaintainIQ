using MaintainIQ.Data.ReadModels;
using MaintainIQ.Data.Repositories;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Domain.ValueObjects;
using MaintainIQ.Services.Advisor;
using MaintainIQ.Services.Analytics;
using MaintainIQ.Services.Auditing;
using MaintainIQ.Services.Failures;
using MaintainIQ.Services.Inventory;
using MaintainIQ.Services.Qr;
using MaintainIQ.Services.Reporting;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.Technicians;
using MaintainIQ.Services.Users;
using MaintainIQ.Services.WorkOrders;
using NSubstitute;

namespace MaintainIQ.Tests.Services;

/// <summary>Faz 9-11 servisleri: yetki, iş emri detayı, stok, kullanıcı, denetim, Advisor kararı ve raporlar.</summary>
public sealed class ManagementServiceTests
{
    private static readonly DateTimeOffset Now = ServiceFixture.Now;

    // ---- Yetki
    [Theory]
    [InlineData(UserRole.Admin, true)]
    [InlineData(UserRole.Supervisor, true)]
    [InlineData(UserRole.Technician, false)]
    [InlineData(UserRole.Operator, true)]
    public async Task PlantCostsAndReports_AreClosedToTechnician(UserRole role, bool allowed)
    {
        var f = As(role);
        var reports = Queries();
        var kpi = new KpiService(reports, f.Permissions, f.Clock, new KpiOptions());
        var calls = new Func<Task>[]
        {
            () => kpi.GetSummaryAsync(AnalyticsScope.Plant, Now.AddDays(-30), Now),
            () => kpi.GetDashboardAsync(AnalyticsScope.Plant, Now.AddDays(-30), Now),
            () => kpi.GetAnalysisAsync(AnalyticsScope.Plant, Now.AddDays(-30), Now),
            () => kpi.GetEquipmentCostAsync(5, Now.AddDays(-30), Now),
            () => Reports(f, reports).BuildAsync(new(ReportKind.Stock, new(2026, 1, 1), new(2026, 2, 1))),
        };

        foreach (var call in calls)
        {
            var error = await Record.ExceptionAsync(call);
            if (allowed) Assert.Null(error); else Assert.IsType<PermissionDeniedException>(error);
        }
    }

    [Theory]
    [InlineData(UserRole.Supervisor)]
    [InlineData(UserRole.Technician)]
    [InlineData(UserRole.Operator)]
    public async Task UserManagement_IsAdminOnly(UserRole role)
    {
        var service = Users(As(role));

        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.GetListAsync());
        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.CreateAsync(new("x", "Parola123", UserRole.Admin, "P1", "A", "B")));
        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.UpdateAsync(new(1, "x", UserRole.Admin, "A", "B")));
        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.SetActiveAsync(1, true));
        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.ResetPasswordAsync(1, "Parola123"));
    }

    [Theory]
    [InlineData(UserRole.Technician)]
    [InlineData(UserRole.Operator)]
    public async Task ManagementReads_AreClosedToTechnicianAndOperator(UserRole role)
    {
        var f = As(role);
        var inventory = Inventory(f);
        var technicians = new TechnicianService(f.Factory, f.CurrentUser, f.Permissions, f.Clock);

        await Assert.ThrowsAsync<PermissionDeniedException>(() => inventory.GetAllAsync());
        await Assert.ThrowsAsync<PermissionDeniedException>(() => inventory.GetBelowMinimumAsync());
        await Assert.ThrowsAsync<PermissionDeniedException>(() => inventory.GetSuppliersAsync());
        await Assert.ThrowsAsync<PermissionDeniedException>(() => technicians.GetAllAsync());
        await Assert.ThrowsAsync<PermissionDeniedException>(() =>
            new AuditQueryService(f.Factory, f.Permissions).SearchAsync(new(Now.AddDays(-1), Now)));
        await Assert.ThrowsAsync<PermissionDeniedException>(() => Recommendations(f).GetAsync(AnalyticsScope.Plant));
    }

    // ---- İş emirleri
    [Fact]
    public async Task WorkOrderList_TechnicianSeesOnlyOwn_EvenWhenAskingForAnother()
    {
        var f = As(UserRole.Technician);
        f.WorkOrders.SearchAsync(Arg.Any<WorkOrderFilter>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<WorkOrderListItemDto>());

        await Orders(f).GetListAsync(new WorkOrderFilter(TechnicianId: 99));

        await f.WorkOrders.Received(1).SearchAsync(Arg.Is<WorkOrderFilter>(x => x.TechnicianId == 7), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WorkOrderDetail_ForeignOrderIsHiddenFromTechnician()
    {
        var f = As(UserRole.Technician);
        f.WorkOrders.GetListItemAsync(1, Arg.Any<CancellationToken>()).Returns(new WorkOrderListItemDto { Id = 1, AssignedTechnicianId = 9 });
        f.WorkOrders.GetListItemAsync(2, Arg.Any<CancellationToken>()).Returns(new WorkOrderListItemDto { Id = 2, AssignedTechnicianId = 7 });

        await Assert.ThrowsAsync<PermissionDeniedException>(() => Orders(f).GetDetailAsync(1));
        Assert.Equal(2, (await Orders(f).GetDetailAsync(2)).Order.Id);
    }

    [Fact]
    public async Task ForeignTechnician_CannotRequestPartsResumeOrComment()
    {
        var f = As(UserRole.Technician);
        f.WorkOrders.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(Order(1, WorkOrderStatus.InProgress, 9));
        f.WorkOrders.GetByIdAsync(2, Arg.Any<CancellationToken>()).Returns(Order(2, WorkOrderStatus.WaitingForParts, 9));
        var service = Orders(f);

        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.RequestPartsAsync(1, "Parça yok"));
        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.ResumeAsync(2));
        await Assert.ThrowsAsync<PermissionDeniedException>(() => service.AddCommentAsync(1, "Not"));
        await f.UnitOfWork.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddComment_StoresAuthorAndAudit()
    {
        var f = As(UserRole.Technician);
        f.WorkOrders.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(Order(1, WorkOrderStatus.InProgress, 7));

        await Orders(f).AddCommentAsync(1, "  Rulman söküldü  ");

        await f.WorkOrders.Received(1).AddCommentAsync(1,
            Arg.Is<WorkOrderComment>(x => x.AuthorPersonId == 7 && x.Text == "Rulman söküldü"), Arg.Any<CancellationToken>());
        await f.Audit.Received(1).AddAsync(Arg.Is<AuditLog>(x => x.Action == "CommentAdded"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reopen_ReturnsConsumedPartsSoSecondCompletionDoesNotDoubleConsume()
    {
        var f = As(UserRole.Supervisor);
        var order = Order(1, WorkOrderStatus.Completed, 9);
        order.AddRehydratedPart(new WorkOrderPart(11, 2m, new Money(10m), Now));
        var part = Part(11, 3m);
        f.WorkOrders.GetWithPartsAsync(1, Arg.Any<CancellationToken>()).Returns(order);
        f.SpareParts.GetForUpdateAsync(11, Arg.Any<CancellationToken>()).Returns(part);
        f.Equipment.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(MachineWithId5());

        await Orders(f).ReopenAsync(1, "Titreşim sürüyor");
        Assert.Equal(5m, part.StockQuantity);
        await Orders(f).CompleteAsync(1, 30);

        Assert.Equal(3m, part.StockQuantity);
        await f.StockMovements.Received(1).AddAsync(Arg.Is<StockMovement>(x => x.Type == StockMovementType.Return && x.Quantity == 2m), Arg.Any<CancellationToken>());
        await f.StockMovements.Received(1).AddAsync(Arg.Is<StockMovement>(x => x.Type == StockMovementType.Consumption), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddPart_ToCompletedOrder_IsRejectedBecauseStockWouldNotChange()
    {
        var f = As(UserRole.Supervisor);
        f.WorkOrders.GetWithPartsAsync(1, Arg.Any<CancellationToken>()).Returns(Order(1, WorkOrderStatus.Completed, 9));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Orders(f).AddPartAsync(1, 11, 1m));

        Assert.Equal("WO-PART-STATE", error.RuleCode);
    }

    [Fact]
    public void OwnWorkSummary_CountsOverdueAndPeriodCompletion()
    {
        WorkOrderListItemDto[] orders =
        [
            new() { Status = WorkOrderStatus.Assigned, PlannedEndAt = Now.AddHours(-1) },
            new() { Status = WorkOrderStatus.InProgress, PlannedEndAt = Now.AddHours(1) },
            new() { Status = WorkOrderStatus.WaitingForParts },
            new() { Status = WorkOrderStatus.Completed, CompletedAt = Now.AddDays(-1), LaborMinutes = 90 },
            new() { Status = WorkOrderStatus.Closed, CompletedAt = Now.AddDays(-60), LaborMinutes = 600 },
            new() { Status = WorkOrderStatus.Cancelled },
        ];

        Assert.Equal(new OwnWorkSummary(3, 1, 1, 1, 1, 1.5m), OwnWorkSummary.Calculate(orders, Now.AddDays(-30), Now));
    }

    // ---- Stok ve tedarikçi
    [Fact]
    public async Task CreatePart_StartsWithZeroStockAndRejectsDuplicateCode()
    {
        var f = As(UserRole.Supervisor);
        f.SpareParts.GetAllAsync(Arg.Any<CancellationToken>()).Returns([Part(1, 5m)]);
        var service = Inventory(f);

        Assert.Equal(104, await service.CreatePartAsync(new("yeni-1", "Filtre", 4m, null, new Money(25m))));
        await f.SpareParts.Received(1).AddAsync(Arg.Is<SparePart>(x => x.Code == "YENI-1" && x.StockQuantity == 0m), Arg.Any<CancellationToken>());
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreatePartAsync(new("p-1", "Kopya", 0m, null, new Money(1m))));
    }

    [Fact]
    public async Task UpdatePart_DoesNotTouchStockOrCost()
    {
        var f = As(UserRole.Supervisor);
        var part = Part(1, 5m);
        f.SpareParts.GetForUpdateAsync(1, Arg.Any<CancellationToken>()).Returns(part);

        await Inventory(f).UpdatePartAsync(1, "Yeni ad", 9m, 3);

        Assert.Equal(("Yeni ad", 9m, 3, 5m, 10m), (part.Name, part.MinimumStock, part.SupplierId, part.StockQuantity, part.UnitCost.Amount));
        Assert.True(part.IsBelowMinimum);
    }

    [Fact]
    public async Task Suppliers_CreateUpdateAndRejectDuplicateCode()
    {
        var f = As(UserRole.Supervisor);
        var supplier = Supplier.Rehydrate(3, "TED-1", "Eski", null, true, Now, Now, [1]);
        f.Suppliers.GetByIdAsync(3, Arg.Any<CancellationToken>()).Returns(supplier);
        f.Suppliers.GetAllAsync(Arg.Any<CancellationToken>()).Returns([supplier]);
        var service = Inventory(f);

        await service.CreateSupplierAsync(new("ted-2", "Yeni", "0212"));
        await service.UpdateSupplierAsync(3, new("TED-1", "Güncel", "a@b", false));

        Assert.Equal(("Güncel", "a@b", false), (supplier.Name, supplier.Contact, supplier.IsActive));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateSupplierAsync(new("ted-1", "Kopya", null)));
    }

    [Fact]
    public async Task PartOptions_ForTechnician_ContainStockWithoutCost()
    {
        var f = As(UserRole.Technician);
        f.SpareParts.GetAllAsync(Arg.Any<CancellationToken>()).Returns([Part(1, 5m)]);

        Assert.Equal(new PartOption(1, "P-1", "Parça 1", 5m), Assert.Single(await Inventory(f).GetOptionsAsync()));
    }

    // ---- Teknisyen
    [Fact]
    public async Task Technician_SpecialtyActivationAndGuards()
    {
        var f = As(UserRole.Supervisor);
        var technician = (Technician)PersonOf(9, UserRole.Technician);
        f.Technicians.GetByIdAsync(9, Arg.Any<CancellationToken>()).Returns(technician);
        f.WorkOrders.SearchAsync(Arg.Is<WorkOrderFilter>(x => x.TechnicianId == 9 && x.OpenOnly), Arg.Any<CancellationToken>())
            .Returns([new WorkOrderListItemDto()]);
        f.People.EmployeeNumberExistsAsync("P-9", Arg.Any<CancellationToken>()).Returns(true);
        var service = new TechnicianService(f.Factory, f.CurrentUser, f.Permissions, f.Clock);

        await service.UpdateAsync(9, "Ali", "Usta", "Hidrolik");
        Assert.Equal("Hidrolik", technician.Specialty);
        Assert.Equal("TECH-OPEN", (await Assert.ThrowsAsync<BusinessRuleException>(() => service.DeactivateAsync(9))).RuleCode);
        Assert.True(technician.IsActive);
        technician.Deactivate();
        await service.ActivateAsync(9);
        Assert.True(technician.IsActive);
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(new("P-9", "A", "B")));
    }

    // ---- Kullanıcılar
    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Supervisor)]
    [InlineData(UserRole.Technician)]
    [InlineData(UserRole.Operator)]
    public async Task CreateUser_CreatesMatchingPersonAndHashedAccount(UserRole role)
    {
        var f = As(UserRole.Admin);
        f.People.AddAsync(Arg.Any<Person>(), Arg.Any<CancellationToken>()).Returns(55);
        UserAccount? saved = null;
        AuditLog? audit = null;
        f.Users.AddAsync(Arg.Do<UserAccount>(x => saved = x), Arg.Any<CancellationToken>()).Returns(60);
        f.Audit.AddAsync(Arg.Do<AuditLog>(x => audit = x), Arg.Any<CancellationToken>()).Returns(1);

        Assert.Equal(60, await Users(f).CreateAsync(new("Yeni.Kisi", "Parola123!", role, "P-10", "Ada", "Kaya", "Elektrik")));

        await f.People.Received(1).AddAsync(Arg.Is<Person>(x => x.Role == role), Arg.Any<CancellationToken>());
        Assert.Equal((55, "yeni.kisi", role), (saved!.PersonId, saved.Username, saved.Role));
        Assert.True(new PasswordHasher().Verify("Parola123!", saved.PasswordHash, saved.PasswordSalt));
        Assert.DoesNotContain("Parola123!", audit!.NewValuesJson);
        Assert.DoesNotContain(saved.PasswordHash, audit.NewValuesJson);
    }

    [Fact]
    public async Task CreateUser_RejectsDuplicateUsernameEmployeeNumberAndWeakPassword()
    {
        var f = As(UserRole.Admin);
        f.Users.GetByUsernameAsync("dolu", Arg.Any<CancellationToken>()).Returns(Account(5, UserRole.Operator));
        f.People.EmployeeNumberExistsAsync("P-1", Arg.Any<CancellationToken>()).Returns(true);
        var service = Users(f);

        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(new("dolu", "Parola123", UserRole.Operator, "P-2", "A", "B")));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(new("bos", "Parola123", UserRole.Operator, "P-1", "A", "B")));
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(new("bos", "kisa", UserRole.Operator, "P-2", "A", "B")));
        await f.Users.DidNotReceive().AddAsync(Arg.Any<UserAccount>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateUser_ForExistingTechnician_LinksWithoutNewPerson()
    {
        var f = As(UserRole.Admin);
        f.People.GetByIdAsync(9, Arg.Any<CancellationToken>()).Returns(PersonOf(9, UserRole.Technician));
        f.Users.GetListAsync(Arg.Any<CancellationToken>()).Returns([]);
        var service = Users(f);

        await service.CreateAsync(new("tek", "Parola123", UserRole.Technician, "", "", "", null, 9));

        await f.Users.Received(1).AddAsync(Arg.Is<UserAccount>(x => x.PersonId == 9), Arg.Any<CancellationToken>());
        await f.People.DidNotReceive().AddAsync(Arg.Any<Person>(), Arg.Any<CancellationToken>());
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(new("tek2", "Parola123", UserRole.Admin, "", "", "", null, 9)));
        f.Users.GetListAsync(Arg.Any<CancellationToken>()).Returns([new UserListItemDto { PersonId = 9 }]);
        await Assert.ThrowsAsync<DomainValidationException>(() => service.CreateAsync(new("tek3", "Parola123", UserRole.Technician, "", "", "", null, 9)));
    }

    [Fact]
    public async Task UpdateUser_ChangesRoleAndPersonTypeTogether()
    {
        var f = As(UserRole.Admin);
        var account = Account(5, UserRole.Technician);
        f.Users.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(account);
        f.People.GetByIdAsync(50, Arg.Any<CancellationToken>()).Returns(PersonOf(50, UserRole.Technician));
        f.WorkOrders.SearchAsync(Arg.Any<WorkOrderFilter>(), Arg.Any<CancellationToken>()).Returns([]);

        await Users(f).UpdateAsync(new(5, "yeni", UserRole.Supervisor, "Can", "Er", "yok sayılır"));

        Assert.Equal((UserRole.Supervisor, "yeni"), (account.Role, account.Username));
        await f.People.Received(1).UpdateAsync(Arg.Is<Person>(x => x is Supervisor && x.Id == 50 && x.FirstName == "Can" && x.RowVersion.Length == 1), Arg.Any<CancellationToken>());

        f.Users.GetByIdAsync(6, Arg.Any<CancellationToken>()).Returns(Account(6, UserRole.Technician));
        f.People.GetByIdAsync(60, Arg.Any<CancellationToken>()).Returns(PersonOf(60, UserRole.Technician));
        f.WorkOrders.SearchAsync(Arg.Any<WorkOrderFilter>(), Arg.Any<CancellationToken>()).Returns([new WorkOrderListItemDto()]);
        Assert.Equal("USER-OPEN", (await Assert.ThrowsAsync<BusinessRuleException>(() =>
            Users(f).UpdateAsync(new(6, "tek", UserRole.Operator, "A", "B")))).RuleCode);
    }

    [Fact]
    public async Task Admin_CannotLockThemselvesOut()
    {
        var f = As(UserRole.Admin);
        f.Users.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(Account(1, UserRole.Admin));
        f.People.GetByIdAsync(10, Arg.Any<CancellationToken>()).Returns(PersonOf(10, UserRole.Admin));
        var service = Users(f);

        await Assert.ThrowsAsync<BusinessRuleException>(() => service.SetActiveAsync(1, false));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.UpdateAsync(new(1, "admin", UserRole.Operator, "A", "B")));
        await Assert.ThrowsAsync<BusinessRuleException>(() => service.ResetPasswordAsync(1, "Parola123"));
    }

    [Fact]
    public async Task ResetPassword_ReplacesHashAndUnlocks_AndActivationIsToggled()
    {
        var f = As(UserRole.Admin);
        var account = Account(5, UserRole.Operator);
        for (var i = 0; i < 5; i++) account.RecordFailedLogin(Now);
        Assert.True(account.IsLocked(Now));
        f.Users.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(account);
        var service = Users(f);

        await service.ResetPasswordAsync(5, "YeniParola1");
        Assert.False(account.IsLocked(Now));
        Assert.True(new PasswordHasher().Verify("YeniParola1", account.PasswordHash, account.PasswordSalt));
        await service.SetActiveAsync(5, false);
        Assert.False(account.IsActive);
        await service.SetActiveAsync(5, true);
        Assert.True(account.IsActive);
    }

    [Fact]
    public async Task TechniciansWithoutAccount_ExcludesLinkedAndInactive()
    {
        var f = As(UserRole.Admin);
        var inactive = (Technician)PersonOf(3, UserRole.Technician);
        inactive.Deactivate();
        f.Technicians.GetAllAsync(Arg.Any<CancellationToken>()).Returns(
            [(Technician)PersonOf(1, UserRole.Technician), (Technician)PersonOf(2, UserRole.Technician), inactive]);
        f.Users.GetListAsync(Arg.Any<CancellationToken>()).Returns([new UserListItemDto { PersonId = 1 }]);

        Assert.Equal(2, Assert.Single(await Users(f).GetTechniciansWithoutAccountAsync()).Id);
    }

    // ---- Denetim ve Advisor kararı
    [Fact]
    public async Task Audit_RejectsReversedRangeAndPassesFilter()
    {
        var f = As(UserRole.Supervisor);
        var service = new AuditQueryService(f.Factory, f.Permissions);
        var filter = new AuditFilter(Now.AddDays(-1), Now, "WorkOrder");

        await service.SearchAsync(filter);

        await f.Audit.Received(1).SearchAsync(filter, Arg.Any<CancellationToken>());
        await Assert.ThrowsAsync<DomainValidationException>(() => service.SearchAsync(new(Now, Now.AddDays(-1))));
    }

    [Fact]
    public async Task Recommendation_DecisionIsStoredAndLatestOneIsShown()
    {
        var f = As(UserRole.Supervisor);
        var first = new Recommendation("R1", RecommendationSeverity.Warning, "Pres: sık arıza", "", ["3 arıza"], "Kısalt", 5);
        var second = new Recommendation("R1", RecommendationSeverity.Warning, new string('x', 200), "", ["3 arıza"], "Kısalt", 6);
        AuditLog? saved = null;
        f.Audit.AddAsync(Arg.Do<AuditLog>(x => saved = x), Arg.Any<CancellationToken>()).Returns(1);
        var service = Recommendations(f, first, second);

        await service.DecideAsync(first, RecommendationDecision.Dismissed, " Yeni makine alındı ");
        AuditListItemDto Entry(long id, string action, string? json, int minutes) => new()
        {
            Id = id, EntityId = saved!.EntityId, Action = action, NewValuesJson = json, PerformedBy = "Ada", PerformedAt = Now.AddMinutes(minutes)
        };
        f.Audit.SearchAsync(Arg.Any<AuditFilter>(), Arg.Any<CancellationToken>())
            .Returns([Entry(1, "Applied", "{}", -5), Entry(2, saved!.Action, saved.NewValuesJson, 0)]);
        var result = await service.GetAsync(AnalyticsScope.Plant);

        Assert.Equal((RecommendationDecision.Dismissed, "Ada", "Yeni makine alındı"), (result[0].Decision!.Value, result[0].DecidedBy, result[0].Note));
        Assert.Null(result[1].Decision);
        await service.DecideAsync(second, RecommendationDecision.Applied, "Tamam");
        Assert.True(saved.EntityId.Length <= 80);
        await Assert.ThrowsAsync<DomainValidationException>(() => service.DecideAsync(first, RecommendationDecision.Applied, " "));
    }

    // ---- KPI ve raporlar
    [Fact]
    public async Task Analysis_UsesClosureDateAndFillsEmptyMonths()
    {
        var f = As(UserRole.Supervisor);
        var kpi = new KpiService(Queries(), f.Permissions, f.Clock, new KpiOptions { HourlyLaborRate = 600m });
        var from = new DateTimeOffset(new DateTime(2026, 9, 1));
        var to = new DateTimeOffset(new DateTime(2026, 12, 1));

        var data = await kpi.GetAnalysisAsync(AnalyticsScope.Plant, from, to);
        var months = (await kpi.GetDashboardAsync(AnalyticsScope.Plant, from, to)).MonthlyMaintenance;

        Assert.Equal(["WO-1", "WO-2"], data.Costs.Select(x => x.OrderNumber));
        Assert.Equal(400m, data.Costs[0].TotalCost); // 100 parça + 30 dk × 600/saat
        Assert.Single(data.Failures);
        Assert.Equal([9, 10, 11], months.Select(x => x.Month));
        Assert.Equal([400m, 0m, 50m], months.Select(x => x.TotalCost));
        Assert.Equal((1, 0), (months[0].PreventiveCount, months[0].CorrectiveCount));
    }

    [Fact]
    public async Task Reports_BuildAllTablesWithMatchingColumns()
    {
        var f = As(UserRole.Operator);
        f.Equipment.GetTreeAsync(Arg.Any<CancellationToken>()).Returns([new EquipmentTreeItemDto { Id = 5, Name = "Pres" }, new EquipmentTreeItemDto { Id = 6, Name = "Pompa" }]);
        f.Equipment.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(MachineWithId5());
        var today = DateOnly.FromDateTime(Now.LocalDateTime);
        f.MaintenancePlans.GetAllAsync(Arg.Any<CancellationToken>()).Returns(
            [Plan(5, today.AddDays(-1)), Plan(5, today.AddDays(400)), Plan(6, today)]);
        f.SpareParts.GetAllAsync(Arg.Any<CancellationToken>()).Returns([Part(2, 9m), Part(1, 1m)]);
        f.Suppliers.GetAllAsync(Arg.Any<CancellationToken>()).Returns([]);
        var service = Reports(f, Queries());
        Task<ReportTable> Build(ReportKind kind, int? equipment = null) =>
            service.BuildAsync(new(kind, new(2026, 9, 1), today, equipment));

        foreach (var kind in Enum.GetValues<ReportKind>().Where(x => x != ReportKind.WorkOrderForm))
        {
            var table = await Build(kind);
            Assert.NotEmpty(table.Rows);
            Assert.All(table.Rows, row => Assert.Equal(table.Columns.Count, row.Length));
        }

        var plans = await Build(ReportKind.MaintenancePlans, 5);
        Assert.Equal("Vadesi geldi", Assert.Single(plans.Rows)[5]);
        var stock = await Build(ReportKind.Stock);
        Assert.Equal(["P-1", "P-2"], stock.Rows.Select(x => x[0]));
        Assert.Contains("100,00 TRY", stock.Summary);
        Assert.Contains("Pres 5 ve alt", (await Build(ReportKind.MonthlyCost, 5)).Scope);
        await Assert.ThrowsAsync<DomainValidationException>(() => service.BuildAsync(new(ReportKind.Stock, today, today.AddDays(-1))));
        await Assert.ThrowsAsync<DomainValidationException>(() => Build(ReportKind.WorkOrderForm));
    }

    [Fact]
    public async Task WorkOrderForm_CalculatesCostFromSnapshots()
    {
        var f = As(UserRole.Supervisor);
        f.WorkOrders.GetListItemAsync(1, Arg.Any<CancellationToken>()).Returns(new WorkOrderListItemDto { Id = 1, EquipmentId = 5, LaborMinutes = 60 });
        f.WorkOrders.GetPartLinesAsync(1, Arg.Any<CancellationToken>()).Returns([new WorkOrderPartLineDto { Quantity = 2m, UnitCost = 15m }]);

        var form = await Reports(f, Queries()).BuildWorkOrderFormAsync(1);

        Assert.Equal((30m, 500m, 530m), (form.PartsCost, form.LaborCost, form.TotalCost));
    }

    // ---- Yardımcılar
    private static ServiceFixture As(UserRole role)
    {
        var fixture = new ServiceFixture();
        fixture.CurrentUser.SignIn(1, 7, "test", role);
        return fixture;
    }

    private static WorkOrderService Orders(ServiceFixture f) => new(f.Factory, f.CurrentUser, f.Permissions, f.Clock);
    private static InventoryService Inventory(ServiceFixture f) => new(f.Factory, f.CurrentUser, f.Permissions, f.Clock);
    private static UserManagementService Users(ServiceFixture f) => new(f.Factory, f.CurrentUser, f.Permissions, new PasswordHasher(), f.Clock);

    private static RecommendationService Recommendations(ServiceFixture f, params Recommendation[] items)
    {
        var advisor = Substitute.For<IMaintenanceAdvisor>();
        advisor.GetRecommendationsAsync(Arg.Any<AnalyticsScope>(), Arg.Any<CancellationToken>()).Returns(items);
        return new(advisor, f.Factory, f.CurrentUser, f.Permissions, f.Clock);
    }

    private static ReportService Reports(ServiceFixture f, IReportQueries queries)
    {
        var options = new KpiOptions { HourlyLaborRate = 500m };
        var failures = Substitute.For<IFailureService>();
        failures.SearchAsync(Arg.Any<FailureFilter>(), Arg.Any<CancellationToken>())
            .Returns([new FailureListItemDto { EquipmentName = "Pres", CauseName = "Elektrik", ReportedAt = Now, Severity = FailureSeverity.Critical }]);
        return new(f.Factory, f.Permissions, f.Clock, queries, new KpiService(queries, f.Permissions, f.Clock, options),
            failures, Orders(f), Substitute.For<IQrService>(), options);
    }

    private static IReportQueries Queries()
    {
        var local = new DateTimeOffset(new DateTime(2026, 9, 15));
        var facts = new KpiFactSet
        {
            Equipment = [new ScopeEquipmentDto { Id = 5, Code = "E-5", Name = "Pres" }],
            Failures =
            [
                new FailureFactDto { EquipmentId = 5, CauseName = "Elektrik", ReportedAt = local, ResolvedAt = local.AddHours(1), Status = FailureStatus.Resolved },
                new FailureFactDto { EquipmentId = 5, ReportedAt = local.AddYears(-1), Status = FailureStatus.Open },
            ],
            WorkOrders =
            [
                Closed("WO-1", local, 30, 100m, true), Closed("WO-2", local.AddMonths(2), 0, 50m, false),
                Closed("WO-ESKİ", local.AddMonths(-3), 60, 999m, false),
                new WorkOrderFactDto { EquipmentId = 5, Number = "WO-AÇIK", Status = WorkOrderStatus.InProgress, CreatedAt = local, PartsCost = 999m },
            ],
        };
        var reports = Substitute.For<IReportQueries>();
        reports.GetKpiFactsAsync(Arg.Any<AnalyticsScope>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(facts);
        reports.GetEquipmentCostsAsync(Arg.Any<AnalyticsScope>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([new EquipmentCostDto { EquipmentId = 5 }]);
        reports.GetTechnicianWorkloadAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns([new TechnicianWorkloadDto { FullName = "Ali Usta", OpenWorkOrders = 2 }]);
        return reports;
    }

    private static WorkOrderFactDto Closed(string number, DateTimeOffset closed, int labor, decimal parts, bool preventive) => new()
    {
        Number = number, EquipmentId = 5, Status = WorkOrderStatus.Closed, IsPreventive = preventive, CreatedAt = closed.AddDays(-1),
        ActualStartAt = closed.AddHours(-5), CompletedAt = closed.AddHours(-2), ClosedAt = closed, LaborMinutes = labor, PartsCost = parts
    };

    private static WorkOrder Order(int id, WorkOrderStatus status, int technicianId) =>
        CorrectiveWorkOrder.Rehydrate(
            id, $"WO-{id}", 5, 70 + id, Priority.Normal, "Onarım", null, status, technicianId,
            status >= WorkOrderStatus.InProgress ? Now.AddHours(-2) : null,
            status == WorkOrderStatus.Completed ? Now.AddHours(-1) : null, null,
            status == WorkOrderStatus.Completed ? 45 : 0, Now.AddDays(-1), Now.AddDays(-1), [1]);

    private static MaintenancePlan Plan(int equipmentId, DateOnly due) =>
        new(equipmentId, "Kontrol", 1, MaintenancePeriodUnit.Month, Priority.Normal, 30, due, Now.AddDays(-5));

    private static SparePart Part(int id, decimal stock) =>
        SparePart.Rehydrate(id, null, $"P-{id}", $"Parça {id}", stock, 2m, 10m, "TRY", Now.AddDays(-1), Now.AddDays(-1), [1]);

    private static Person PersonOf(int id, UserRole role) =>
        Person.Rehydrate(id, role, $"P-{id}", "Ad", "Soyad", role == UserRole.Technician ? "Mekanik" : null, true, Now.AddDays(-1), Now.AddDays(-1), [1]);

    private static UserAccount Account(int id, UserRole role) =>
        UserAccount.Rehydrate(id, id * 10, $"user{id}", role, "hash", "salt", true, 0, null, Now.AddDays(-1), Now.AddDays(-1), [1]);

    private static Equipment MachineWithId5() => Equipment.Rehydrate(
        5, null, "E-5", "Pres 5", "Hat", null, EquipmentStatus.Operational, false, Now.AddDays(-1), Now.AddDays(-1), [1]);
}
