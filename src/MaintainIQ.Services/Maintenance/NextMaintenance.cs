using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;

namespace MaintainIQ.Services.Maintenance;

/// <summary>
/// Ekipmanın sıradaki bakımı. Takvim planında <see cref="DueDate"/>, çalışma saati planında
/// <see cref="RemainingHours"/> doludur.
/// </summary>
public sealed record NextMaintenance(int EquipmentId, string PlanName, DateOnly? DueDate, decimal? RemainingHours, bool IsDue)
{
    /// <summary>
    /// Her ekipman için tek kayıt seçer: önce vadesi gelen plan, sonra en yakın takvim vadesi,
    /// takvim planı yoksa kalan saati en az olan plan. Pasif planlar sayılmaz.
    /// </summary>
    public static IReadOnlyDictionary<int, NextMaintenance> ByEquipment(IEnumerable<MaintenancePlan> plans, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(plans);
        return plans
            .Where(plan => plan.IsActive)
            .Select(plan => Create(plan, today))
            .GroupBy(item => item.EquipmentId)
            .ToDictionary(
                group => group.Key,
                group => group
                    .OrderByDescending(item => item.IsDue)
                    .ThenBy(item => item.DueDate ?? DateOnly.MaxValue)
                    .ThenBy(item => item.RemainingHours ?? decimal.MaxValue)
                    .ThenBy(item => item.PlanName, StringComparer.Ordinal)
                    .First());
    }

    private static NextMaintenance Create(MaintenancePlan plan, DateOnly today) =>
        plan.PeriodUnit == MaintenancePeriodUnit.WorkingHour
            ? new(plan.EquipmentId, plan.Name, null,
                plan.NextDueOperatingHours is decimal due ? Math.Max(0m, due - plan.RecordedOperatingHours) : null, plan.IsDue(today))
            : new(plan.EquipmentId, plan.Name, plan.NextDueDate, null, plan.IsDue(today));
}
