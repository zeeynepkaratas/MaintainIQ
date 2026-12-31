using MaintainIQ.Data.ReadModels;
using MaintainIQ.Data.Repositories;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;
using MaintainIQ.Domain.ValueObjects;
using MaintainIQ.Services.Authentication;
using MaintainIQ.Services.Security;
using MaintainIQ.Services.WorkOrders;
using NSubstitute;

namespace MaintainIQ.Tests.Services;

/// <summary>Sunum senaryosu gerçek servislerle bellekte çalışır. SQL kısıtlarını ve sorgularını doğrulamaz.</summary>
public sealed class DemoSetupTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 14, 0, 0, TimeSpan.FromHours(3));

    [Fact]
    public async Task Setup_creates_every_state_and_is_repeatable()
    {
        var store = new MemoryStore();
        await RunAsync(store, Now);

        Assert.Equal([UserRole.Supervisor, UserRole.Technician, UserRole.Operator], store.Users.Select(x => x.Role));
        var states = store.Orders.Select(x => x.Status).ToHashSet();
        foreach (var expected in new[] { WorkOrderStatus.Created, WorkOrderStatus.Assigned, WorkOrderStatus.InProgress, WorkOrderStatus.WaitingForParts, WorkOrderStatus.Completed, WorkOrderStatus.Closed })
            Assert.Contains(expected, states);
        Assert.True(store.Orders.OfType<PreventiveWorkOrder>().Count(x => x.Status == WorkOrderStatus.Closed) >= 10);
        Assert.Contains(store.Failures, x => x.Status == FailureStatus.Open);
        Assert.Contains(store.Parts, x => x.IsBelowMinimum);
        Assert.All(store.Movements, x => Assert.True(x.ResultingQuantity >= 0 && x.CreatedAt <= Now));
        Assert.All(store.Orders.Where(x => x.Status == WorkOrderStatus.Closed), x => Assert.True(x.CreatedAt <= x.ActualStartAt && x.ActualStartAt < x.CompletedAt && x.CompletedAt < x.ClosedAt));

        var before = Snapshot(store);
        await RunAsync(store, Now.AddDays(4));
        Assert.Equal(before, Snapshot(store));
    }

    [Fact]
    public async Task Repeating_setup_does_not_touch_work_the_presenter_moved_forward()
    {
        var store = new MemoryStore();
        await RunAsync(store, Now);
        var assigned = store.Orders.Single(x => x.Status == WorkOrderStatus.Assigned);
        assigned.Start(assigned.AssignedTechnicianId!.Value, false, Now.AddHours(1));
        store.History.Add((assigned.Id, assigned.StatusHistory.Last()));
        await RunAsync(store, Now.AddDays(1));
        Assert.Equal(WorkOrderStatus.InProgress, assigned.Status);
    }

    private static async Task RunAsync(MemoryStore store, DateTimeOffset now)
    {
        var setup = new DemoSetup(store.Factory, new PasswordHasher(), new AuthenticatedUser(900, 900, DemoSetup.AdminUsername, UserRole.Admin), now);
        await setup.EnsureAccountsAsync("Yerel-demo-parolasi");
        await setup.EnsureDataAsync();
    }

    private static string Snapshot(MemoryStore store) => string.Join('|',
        store.Equipment.Count, store.Failures.Count, store.Orders.Count, store.Parts.Count, store.Movements.Count, store.Plans.Count, store.Users.Count, store.Technicians.Count,
        store.History.Count, store.Comments.Count, store.Audit, string.Join(',', store.Orders.Select(x => $"{x.Id}:{x.Status}")), string.Join(',', store.Parts.Select(x => x.StockQuantity)));

    private sealed class MemoryStore
    {
        private readonly ServiceFixture _fixture = new();
        public List<Equipment> Equipment { get; } = [];
        public List<Failure> Failures { get; } = [];
        public List<WorkOrder> Orders { get; } = [];
        public List<SparePart> Parts { get; } = [];
        public List<StockMovement> Movements { get; } = [];
        public List<MaintenancePlan> Plans { get; } = [];
        public List<UserAccount> Users { get; } = [];
        public List<Supplier> Suppliers { get; } = [];
        public List<Person> People { get; } = [];
        public List<(int Order, WorkOrderStatusHistoryEntry Entry)> History { get; } = [];
        public List<(int Order, WorkOrderComment Comment)> Comments { get; } = [];
        public int Audit { get; private set; }
        public IReadOnlyList<Technician> Technicians => People.OfType<Technician>().ToArray();
        public MaintainIQ.Services.Persistence.IServiceDataSessionFactory Factory => _fixture.Factory;

        public MemoryStore()
        {
            Map(_fixture.Equipment, Equipment);
            Map(_fixture.Failures, Failures);
            Map(_fixture.WorkOrders, Orders);
            Map(_fixture.SpareParts, Parts);
            Map(_fixture.StockMovements, Movements);
            Map(_fixture.MaintenancePlans, Plans);
            Map(_fixture.Users, Users);
            Map(_fixture.Suppliers, Suppliers);
            var token = Arg.Any<CancellationToken>;
            _fixture.Equipment.SearchAsync(Arg.Any<string>(), token()).Returns(call => List(Equipment.Where(x => x.Code.Contains(call.Arg<string>()))));
            _fixture.Failures.GetCausesAsync(token()).Returns(_ => List(new[] { "MECHANICAL", "ELECTRICAL", "ELECTRONIC", "HYDRAULIC", "PNEUMATIC", "OPERATOR", "OTHER" }.Select((x, i) => new FailureCauseOption(i + 1, x, x))));
            _fixture.Failures.GetListAsync(token()).Returns(_ => List(Failures.Select(x => new FailureListItemDto
            {
                Id = x.Id, EquipmentId = x.EquipmentId, Status = x.Status, Severity = x.Severity, Description = x.Description, ReportedAt = x.ReportedAt,
                WorkOrderNumber = Orders.OfType<CorrectiveWorkOrder>().FirstOrDefault(o => o.FailureId == x.Id)?.Number
            })));
            _fixture.WorkOrders.GetWithPartsAsync(Arg.Any<int>(), token()).Returns(call => Orders.SingleOrDefault(x => x.Id == call.Arg<int>()));
            _fixture.WorkOrders.GetListItemAsync(Arg.Any<int>(), token()).Returns(call => Item(Orders.Single(x => x.Id == call.Arg<int>())));
            _fixture.WorkOrders.SearchAsync(Arg.Any<WorkOrderFilter>(), token()).Returns(call =>
            {
                var filter = call.Arg<WorkOrderFilter>();
                return List(Orders.Where(x => filter.EquipmentId is null || x.EquipmentId == filter.EquipmentId).Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).Select(Item));
            });
            _fixture.WorkOrders.GetHistoryAsync(Arg.Any<int>(), token()).Returns(call => List(History.Where(x => x.Order == call.Arg<int>()).Select(x => new WorkOrderHistoryDto { ToStatus = x.Entry.ToStatus })));
            _fixture.WorkOrders.GetCommentsAsync(Arg.Any<int>(), token()).Returns(call => List(Comments.Where(x => x.Order == call.Arg<int>()).Select(x => new WorkOrderCommentDto { Text = x.Comment.Text })));
            _fixture.WorkOrders.GetPartLinesAsync(Arg.Any<int>(), token()).Returns(call => List(Orders.Single(x => x.Id == call.Arg<int>()).Parts.Select(x => new WorkOrderPartLineDto { SparePartId = x.SparePartId, Quantity = x.Quantity })));
            _fixture.WorkOrders.When(x => x.AddStatusHistoryAsync(Arg.Any<int>(), Arg.Any<WorkOrderStatusHistoryEntry>(), token())).Do(call => History.Add((call.Arg<int>(), call.Arg<WorkOrderStatusHistoryEntry>())));
            _fixture.WorkOrders.When(x => x.AddCommentAsync(Arg.Any<int>(), Arg.Any<WorkOrderComment>(), token())).Do(call => Comments.Add((call.Arg<int>(), call.Arg<WorkOrderComment>())));
            _fixture.WorkOrders.ExistsPreventiveOccurrenceAsync(Arg.Any<int>(), Arg.Any<DateOnly>(), token()).Returns(call =>
                Orders.OfType<PreventiveWorkOrder>().Any(x => x.MaintenancePlanId == call.Arg<int>() && x.DueDate == call.Arg<DateOnly>()));
            _fixture.SpareParts.GetForUpdateAsync(Arg.Any<int>(), token()).Returns(call => Parts.SingleOrDefault(x => x.Id == call.Arg<int>()));
            _fixture.MaintenancePlans.GetDueAsync(Arg.Any<DateOnly>(), token()).Returns(call => List(Plans.Where(x => x.IsDue(call.Arg<DateOnly>()))));
            _fixture.Technicians.GetAllAsync(token()).Returns(_ => Task.FromResult(Technicians));
            _fixture.Technicians.GetByIdAsync(Arg.Any<int>(), token()).Returns(call => Technicians.SingleOrDefault(x => x.Id == call.Arg<int>()));
            _fixture.Technicians.AddAsync(Arg.Any<Technician>(), token()).Returns(call => Add(People, call.Arg<Technician>()));
            _fixture.People.AddAsync(Arg.Any<Person>(), token()).Returns(call => Add(People, call.Arg<Person>()));
            _fixture.People.GetByIdAsync(Arg.Any<int>(), token()).Returns(call => People.SingleOrDefault(x => x.Id == call.Arg<int>()));
            _fixture.People.EmployeeNumberExistsAsync(Arg.Any<string>(), token()).Returns(call => People.Any(x => x.EmployeeNumber == call.Arg<string>()));
            _fixture.Users.GetByUsernameAsync(Arg.Any<string>(), token()).Returns(call => Users.SingleOrDefault(x => x.Username == call.Arg<string>()));
            _fixture.Users.GetListAsync(token()).Returns(_ => List(Users.Select(x => new UserListItemDto { Id = x.Id, PersonId = x.PersonId, Username = x.Username, Role = x.Role, IsActive = true })));
            _fixture.Audit.AddAsync(Arg.Any<AuditLog>(), token()).Returns(_ => ++Audit);
        }

        private static WorkOrderListItemDto Item(WorkOrder x) => new()
        {
            Id = x.Id, Number = x.Number, EquipmentId = x.EquipmentId, Status = x.Status, AssignedTechnicianId = x.AssignedTechnicianId, Description = x.Description,
            IsPreventive = x is PreventiveWorkOrder, DueDate = (x as PreventiveWorkOrder)?.DueDate.ToDateTime(TimeOnly.MinValue)
        };

        private static void Map<T>(IRepository<T> repository, List<T> rows) where T : BaseEntity
        {
            repository.AddAsync(Arg.Any<T>(), Arg.Any<CancellationToken>()).Returns(call => Add(rows, call.Arg<T>()));
            repository.GetAllAsync(Arg.Any<CancellationToken>()).Returns(_ => List(rows));
            repository.GetByIdAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(call => rows.SingleOrDefault(x => x.Id == call.Arg<int>()));
        }

        private static int Add<T>(List<T> rows, T entity) where T : BaseEntity
        {
            entity.RestorePersistenceState(rows.Count + 1, entity.CreatedAt, entity.UpdatedAt, [1]);
            rows.Add(entity);
            return entity.Id;
        }

        private static Task<IReadOnlyList<T>> List<T>(IEnumerable<T> rows) => Task.FromResult<IReadOnlyList<T>>(rows.ToArray());
    }
}

public sealed class ScheduleConflictTests
{
    private static WorkOrderListItemDto Order(int id, int? technician, int from, int to, WorkOrderStatus status = WorkOrderStatus.Assigned) => new()
    {
        Id = id, AssignedTechnicianId = technician, Status = status,
        PlannedStartAt = new DateTimeOffset(2026, 12, 1, from, 0, 0, TimeSpan.Zero), PlannedEndAt = new DateTimeOffset(2026, 12, 1, to, 0, 0, TimeSpan.Zero)
    };

    [Fact]
    public void Find_returns_only_overlapping_active_orders_of_same_technician()
    {
        var found = ScheduleConflicts.Find(
        [
            Order(1, 1, 8, 12), Order(2, 1, 11, 13), Order(3, 1, 13, 14), Order(4, 2, 8, 12), Order(5, 1, 8, 12, WorkOrderStatus.Completed), Order(6, null, 8, 12)
        ]);
        Assert.Equal([1, 2], found.Order());
    }
}
