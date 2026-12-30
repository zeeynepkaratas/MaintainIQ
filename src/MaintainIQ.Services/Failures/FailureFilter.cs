using MaintainIQ.Data.ReadModels;
using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Enums;

namespace MaintainIQ.Services.Failures;

public sealed record FailureFilter(DateOnly? From = null, DateOnly? To = null, int? EquipmentId = null,
    bool IncludeDescendants = true, FailureSeverity? Severity = null, FailureStatus? Status = null);

public static class FailureFiltering
{
    public static IReadOnlyList<FailureListItemDto> Apply(IReadOnlyList<FailureListItemDto> rows,
        IReadOnlyList<EquipmentTreeItemDto> tree, FailureFilter filter, TimeZoneInfo? timeZone = null)
    {
        if (filter.From is { } from && filter.To is { } to && from > to)
            throw new DomainValidationException("Başlangıç tarihi bitiş tarihinden sonra olamaz.");
        HashSet<int>? equipmentIds = null;
        if (filter.EquipmentId is int root)
        {
            equipmentIds = [root];
            if (filter.IncludeDescendants)
            {
                var children = tree.Where(x => x.ParentId.HasValue).ToLookup(x => x.ParentId!.Value, x => x.Id);
                var pending = new Queue<int>();
                pending.Enqueue(root);
                while (pending.TryDequeue(out var parent))
                    foreach (var child in children[parent]) if (equipmentIds.Add(child)) pending.Enqueue(child);
            }
        }
        var zone = timeZone ?? TimeZoneInfo.Local;
        return rows.Where(row =>
        {
            var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(row.ReportedAt, zone).DateTime);
            return (equipmentIds is null || equipmentIds.Contains(row.EquipmentId))
                && (filter.From is null || date >= filter.From)
                && (filter.To is null || date <= filter.To)
                && (filter.Severity is null || row.Severity == filter.Severity)
                && (filter.Status is null || row.Status == filter.Status);
        }).ToArray();
    }
}
