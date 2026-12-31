using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Enums;

namespace MaintainIQ.Services.WorkOrders;

/// <summary>Aynı teknisyenin planı çakışan iş emirleri. BR-12 ile aynı durumları ve sınırları kullanır.</summary>
public static class ScheduleConflicts
{
    public static IReadOnlySet<int> Find(IEnumerable<WorkOrderListItemDto> orders)
    {
        ArgumentNullException.ThrowIfNull(orders);
        var result = new HashSet<int>();
        var planned = orders.Where(order =>
            order.AssignedTechnicianId is not null && order.PlannedStartAt is not null && order.PlannedEndAt is not null
            && order.Status is (WorkOrderStatus.Assigned or WorkOrderStatus.InProgress or WorkOrderStatus.WaitingForParts));
        foreach (var group in planned.GroupBy(order => order.AssignedTechnicianId))
        {
            var items = group.OrderBy(order => order.PlannedStartAt).ToArray();
            for (var i = 0; i < items.Length; i++)
            {
                for (var j = i + 1; j < items.Length && items[j].PlannedStartAt < items[i].PlannedEndAt; j++)
                {
                    result.Add(items[i].Id);
                    result.Add(items[j].Id);
                }
            }
        }

        return result;
    }
}
