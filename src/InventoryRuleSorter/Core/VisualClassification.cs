#nullable enable
using System;
using System.Linq;

namespace InventoryRuleSorter;

internal enum VisualItemKind { Equipment, Tool, Container, LiquidContainer, Fallback, MaterialRecipe, Material, Vanilla, Other }

/// <summary>Visual groups and ordering bands for tool strengths and raw materials.</summary>
internal readonly struct VisualClassification : IComparable<VisualClassification>, IEquatable<VisualClassification>
{
    private enum Kind
    {
        Equipment, Cutting, Hammering, OtherSingle, Multiple, ToolWithoutQuality, Container, LiquidContainer,
        VanillaGroup, Recipe,
        MaterialGroup, MaterialRecipe, Material,
        Other, FallbackOther
    }

    private readonly Kind kind;
    private readonly double[] levels;
    private readonly string? slot;
    private readonly bool materialProduct;
    private readonly ItemInfo? liquid;
    internal string Key { get; }
    internal bool UsesRecipeOrder => kind is not (Kind.MaterialRecipe or Kind.Other);
    internal bool UsesMaterialFamilies => kind == Kind.MaterialGroup;

    private VisualClassification(Kind kind, string key, double[]? levels = null, string? slot = null,
        bool materialProduct = false, ItemInfo? liquid = null) =>
        (this.kind, Key, this.levels, this.slot, this.materialProduct, this.liquid) =
        (kind, key, levels ?? Array.Empty<double>(), slot, materialProduct, liquid);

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
        // Capacity is a sorting band, not an outline boundary. Missing values come last.
        if (itemKind == VisualItemKind.Container)
            return new(Kind.Container, "container", new[] { item.ContainerCapacity ?? double.PositiveInfinity });
        if (itemKind == VisualItemKind.LiquidContainer)
            return new(Kind.LiquidContainer, "liquid-container", new[] { item.LiquidCapacity ?? double.PositiveInfinity }, liquid: item);
        if (itemKind == VisualItemKind.Fallback && profile != null && profile.HasSourceRule(item))
            itemKind = item.IsRecipeMaterial || profile.HasCustomTag(item, BuiltInTags.MaterialPath) ? VisualItemKind.Material : VisualItemKind.Other;
        if (itemKind == VisualItemKind.Fallback)
        {
            if (item.MatchesRecipe(null, CraftingRole.Material | CraftingRole.Product) || item.RecipeConsumers.Any())
                return new(Kind.Recipe, "recipe");
            return new(Kind.FallbackOther, "other");
        }
        if (itemKind == VisualItemKind.MaterialRecipe)
        {
            if (item.FirstTierMaterial is { } family)
                return new(Kind.MaterialRecipe, "material:" + family.Root, materialProduct: !family.IsRoot);
            return new(Kind.Material, "material");
        }
        if (itemKind == VisualItemKind.Material)
        {
            if (item.MaterialDependencyGroup is { } group)
                return new(Kind.MaterialGroup, "material:group:" + group);
            return new(Kind.Material, "material");
        }
        if (itemKind == VisualItemKind.Vanilla && VanillaVisualGroups.Find(item) is { } purpose)
            return new(Kind.VanillaGroup, purpose);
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
        if (kind == Kind.LiquidContainer)
            return RuleSorter.CompareLiquidContents(liquid!, other.liquid!, descending: false);
        return materialProduct.CompareTo(other.materialProduct);
    }

    public bool Equals(VisualClassification other) => CompareTo(other) == 0;
    public override bool Equals(object? other) => other is VisualClassification group && Equals(group);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Key, StringComparer.Ordinal);
        hash.Add(materialProduct);
        foreach (double level in levels) hash.Add(level);
        if (liquid != null)
        {
            foreach (var quality in liquid.LiquidQualities) hash.Add(quality, StringComparer.OrdinalIgnoreCase);
            foreach (var id in liquid.LiquidTypeIds) hash.Add(id, StringComparer.OrdinalIgnoreCase);
        }
        return hash.ToHashCode();
    }
}
