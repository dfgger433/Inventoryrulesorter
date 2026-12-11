#nullable enable
using System;
using System.Globalization;
using System.Linq;

namespace InventoryRuleSorter;

/// <summary>A hard boundary within a VisualSimilarity stage. The same key identifies its group in the UI.</summary>
internal readonly struct VisualClassification : IComparable<VisualClassification>
{
    private enum Kind { Equipment, Cutting, Hammering, OtherSingle, Multiple, ToolWithoutQuality, Other }

    private readonly Kind kind;
    private readonly int count;
    internal string Key { get; }

    private VisualClassification(Kind kind, string key, int count = 0) => (this.kind, Key, this.count) = (kind, key, count);

    internal static string GetKey(ItemInfo item) => From(item).Key;

    internal static VisualClassification From(ItemInfo item)
    {
        // The native wearSlotId is null when unset. Mod slots are free-form identifiers.
        if (!string.IsNullOrWhiteSpace(item.EquipmentSlot))
            return new(Kind.Equipment, "equipment:" + item.EquipmentSlot.Trim().ToLowerInvariant());

        var qualities = item.CraftingQualities; // Snapshot keys are trimmed and case-insensitively distinct.
        bool isTool = (item.CraftingRoles.GetValueOrDefault() & CraftingRole.Tool) != 0 ||
            string.Equals(item.Category.Trim(), "tool", StringComparison.OrdinalIgnoreCase) ||
            item.Tags.Contains("tool", StringComparer.OrdinalIgnoreCase);
        if (!isTool && !item.CraftingRoles.HasValue)
        {
            // The recipe registry may not be ready for a catalog preview. These native capabilities
            // identify retained tool inputs; arbitrary custom quality IDs can also describe materials.
            isTool = qualities.ContainsKey("cutting") || qualities.ContainsKey("hammering") ||
                qualities.ContainsKey("firestarter") || qualities.ContainsKey("heatsource");
        }
        if (!isTool) return new(Kind.Other, "other");
        if (qualities.Count == 0) return new(Kind.ToolWithoutQuality, "tool:none");
        if (qualities.Count > 1)
            return new(Kind.Multiple, "tool:multi:" + qualities.Count.ToString(CultureInfo.InvariantCulture), qualities.Count);

        string id = qualities.Keys.First().ToLowerInvariant();
        Kind kind = id switch { "cutting" => Kind.Cutting, "hammering" => Kind.Hammering, _ => Kind.OtherSingle };
        return new(kind, "tool:single:" + id);
    }

    public int CompareTo(VisualClassification other)
    {
        int order = kind.CompareTo(other.kind);
        if (order != 0) return order;
        order = count.CompareTo(other.count);
        return order != 0 ? order : string.CompareOrdinal(Key, other.Key);
    }
}
