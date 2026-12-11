#nullable enable
using System;
using System.Linq;

namespace InventoryRuleSorter;

internal enum VisualItemKind { Equipment, Tool, Material, Other }

/// <summary>Visual groups and the tool strength bands inside them. The UI key excludes strength.</summary>
internal readonly struct VisualClassification : IComparable<VisualClassification>, IEquatable<VisualClassification>
{
    private enum Kind { Equipment, Cutting, Hammering, OtherSingle, Multiple, ToolWithoutQuality, Material, Other }

    private readonly Kind kind;
    private readonly double[] levels;
    private readonly string? slot;
    internal string Key { get; }

    private VisualClassification(Kind kind, string key, double[]? levels = null, string? slot = null) =>
        (this.kind, Key, this.levels, this.slot) = (kind, key, levels ?? Array.Empty<double>(), slot);

    internal static string GetKey(ItemInfo item) => From(item, null).Key;
    internal static string GetOutlineKey(ItemInfo item, SimilarityScript? script, SortProfile profile)
    {
        var group = From(item, script, profile);
        return group.kind == Kind.Equipment ? EquipmentKey(group.slot) : group.Key;
    }

    private static string EquipmentKey(string? slot) => slot == null ? "equipment" : "equipment:" + slot;

    internal static VisualClassification From(ItemInfo item, SimilarityScript? script, SortProfile? profile = null)
    {
        string? slot = string.IsNullOrWhiteSpace(item.EquipmentSlot) ? null : item.EquipmentSlot.Trim().ToLowerInvariant();
        var itemKind = script?.ClassifyItem(item, profile ?? SortProfile.Empty);
        if (itemKind == null)
        {
            bool IsTool() => script?.IsTool(item) ?? SimilarityScript.IsDefaultTool(item);
            itemKind = slot != null ? VisualItemKind.Equipment : IsTool() ? VisualItemKind.Tool : VisualItemKind.Other;
        }
        if (itemKind == VisualItemKind.Equipment)
        {
            var family = EquipmentVisualFamily.GetKey(item);
            var key = EquipmentKey(slot);
            return new(Kind.Equipment, family == null ? key : key + "/" + family, slot: slot);
        }
        if (itemKind == VisualItemKind.Material) return new(Kind.Material, "material");
        if (itemKind != VisualItemKind.Tool) return new(Kind.Other, "other");
        var qualities = item.CraftingQualities;
        if (qualities.Count == 0) return new(Kind.ToolWithoutQuality, "tool:none");
        if (qualities.Count > 1)
        {
            // Compare the strongest capability first, then the next strongest on a tie.
            var levels = qualities.Values.OrderByDescending(level => level).ToArray();
            return new(Kind.Multiple, "tool:multi:" + qualities.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), levels);
        }

        var quality = qualities.First();
        string id = quality.Key.ToLowerInvariant();
        Kind kind = id switch { "cutting" => Kind.Cutting, "hammering" => Kind.Hammering, _ => Kind.OtherSingle };
        return new(kind, "tool:single:" + id, new[] { quality.Value });
    }

    public int CompareTo(VisualClassification other)
    {
        int order = kind.CompareTo(other.kind);
        if (order != 0) return order;
        order = string.CompareOrdinal(slot, other.slot);
        if (order != 0) return order;
        order = levels.Length.CompareTo(other.levels.Length);
        if (order != 0) return order;
        order = string.CompareOrdinal(Key, other.Key);
        if (order != 0) return order;
        for (int i = 0; i < levels.Length; i++)
        {
            order = levels[i].CompareTo(other.levels[i]);
            if (order != 0) return order;
        }
        return 0;
    }

    public bool Equals(VisualClassification other) => CompareTo(other) == 0;
    public override bool Equals(object? other) => other is VisualClassification group && Equals(group);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Key, StringComparer.Ordinal);
        foreach (double level in levels) hash.Add(level);
        return hash.ToHashCode();
    }
}
