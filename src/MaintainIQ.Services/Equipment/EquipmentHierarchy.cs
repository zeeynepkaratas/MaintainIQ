using MaintainIQ.Data.ReadModels;

namespace MaintainIQ.Services.Equipment;

/// <summary>
/// Taşıma ekranının erken geri bildirimi için ağaç kuralları. Kesin kontrol (BR-07) transaction
/// içinde <see cref="EquipmentService.MoveAsync"/> tarafından yapılır.
/// </summary>
public static class EquipmentHierarchy
{
    /// <summary>Hedef; ekipmanın kendisi veya altındaki bir düğüm değilse geçerlidir. Null kök demektir.</summary>
    public static bool IsAllowedParent(IReadOnlyList<EquipmentTreeItemDto> items, int equipmentId, int? parentId)
    {
        ArgumentNullException.ThrowIfNull(items);
        var parents = items.ToDictionary(item => item.Id, item => item.ParentId);
        if (!parents.ContainsKey(equipmentId))
        {
            return false;
        }

        var visited = new HashSet<int>();
        for (var current = parentId; current is int id; current = parents[id])
        {
            if (id == equipmentId || !parents.ContainsKey(id) || !visited.Add(id))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Geçerli bir hedef olmasının yanında yerin gerçekten değişmesini de ister.</summary>
    public static bool CanMove(IReadOnlyList<EquipmentTreeItemDto> items, int equipmentId, int? parentId) =>
        IsAllowedParent(items, equipmentId, parentId)
        && items.First(item => item.Id == equipmentId).ParentId != parentId;
}
