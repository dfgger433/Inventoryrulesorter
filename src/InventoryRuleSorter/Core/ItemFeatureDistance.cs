#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace InventoryRuleSorter;

/// <summary>Prepared snapshot features for repeated, symmetric per-field comparisons.</summary>
internal sealed class ItemFeatureDistance
{
    // Only field operations are shared; item data never leaves the instance. This is also the
    // allowlist, so validation and evaluation always recognize exactly the same spellings.
    private delegate double Metric(ItemFeatureDistance a, ItemFeatureDistance b);
    private static readonly IReadOnlyDictionary<string, Metric> Metrics = new ReadOnlyDictionary<string, Metric>(
        new Dictionary<string, Metric>(StringComparer.Ordinal)
        {
            [nameof(ItemInfo.Id)] = (a, b) => TextDistance(a.id, b.id),
            [nameof(ItemInfo.Name)] = (a, b) => TextDistance(a.name, b.name),
            [nameof(ItemInfo.IconName)] = (a, b) => TextDistance(a.iconName, b.iconName),
            [nameof(ItemInfo.IconShape)] = (a, b) => CategoryDistance(a.item.IconShape, b.item.IconShape),
            [nameof(ItemInfo.WearableVisualOffset)] = (a, b) => a.item.WearableVisualOffset == b.item.WearableVisualOffset ? 0 : 1,
            [nameof(ItemInfo.IconAspect)] = (a, b) => Number(a.item.IconAspect, b.item.IconAspect),
            [nameof(ItemInfo.ModId)] = (a, b) => CategoryDistance(a.modId, b.modId),
            [nameof(ItemInfo.ModName)] = (a, b) => CategoryDistance(a.modName, b.modName),
            [nameof(ItemInfo.Category)] = (a, b) => CategoryDistance(a.category, b.category),
            [nameof(ItemInfo.EquipmentSlot)] = (a, b) => CategoryDistance(a.slot, b.slot),
            [nameof(ItemInfo.AmmoType)] = (a, b) => CategoryDistance(a.ammoType, b.ammoType),
            [nameof(ItemInfo.BatteryType)] = (a, b) => CategoryDistance(a.batteryType, b.batteryType),
            [nameof(ItemInfo.IsVanilla)] = (a, b) => a.item.IsVanilla == b.item.IsVanilla ? 0 : 1,
            [nameof(ItemInfo.Wearable)] = (a, b) => a.item.Wearable == b.item.Wearable ? 0 : 1,
            [nameof(ItemInfo.CraftingRoles)] = (a, b) => RoleDistance(a.item.CraftingRoles, b.item.CraftingRoles),
            [nameof(ItemInfo.Tags)] = (a, b) => EntryDistance(a.tags, b.tags),
            [nameof(ItemInfo.LiquidQualities)] = (a, b) => EntryDistance(a.liquidQualities, b.liquidQualities),
            [nameof(ItemInfo.CraftingQualities)] = (a, b) => EntryDistance(a.qualities, b.qualities),
            [nameof(ItemInfo.LiquidContents)] = (a, b) => EntryDistance(a.liquids, b.liquids),
            [nameof(ItemInfo.Weight)] = (a, b) => Number(a.item.Weight, b.item.Weight),
            [nameof(ItemInfo.Value)] = (a, b) => Number(a.item.Value, b.item.Value),
            [nameof(ItemInfo.Condition)] = (a, b) => Number(a.item.Condition, b.item.Condition),
            [nameof(ItemInfo.Count)] = (a, b) => Number(a.item.Count, b.item.Count),
            [nameof(ItemInfo.RegistryOrder)] = (a, b) => Number(a.item.RegistryOrder, b.item.RegistryOrder),
            [nameof(ItemInfo.AmmoRounds)] = (a, b) => Number(a.item.AmmoRounds, b.item.AmmoRounds),
            [nameof(ItemInfo.AmmoMaxRounds)] = (a, b) => Number(a.item.AmmoMaxRounds, b.item.AmmoMaxRounds),
            [nameof(ItemInfo.BatteryCharge)] = (a, b) => Number(a.item.BatteryCharge, b.item.BatteryCharge),
            [nameof(ItemInfo.BatteryMaxCharge)] = (a, b) => Number(a.item.BatteryMaxCharge, b.item.BatteryMaxCharge),
            [nameof(ItemInfo.LiquidTotal)] = (a, b) => Number(a.item.LiquidTotal, b.item.LiquidTotal),
            [nameof(ItemInfo.LiquidCapacity)] = (a, b) => Number(a.item.LiquidCapacity, b.item.LiquidCapacity),
        });

    private readonly ItemInfo item;
    private readonly long[] id, name, iconName;
    private readonly string modId, modName, category, slot, ammoType, batteryType;
    private readonly KeyValuePair<string, double>[] tags, liquidQualities, qualities, liquids;

    internal ItemFeatureDistance(ItemInfo item)
    {
        this.item = item ?? throw new ArgumentNullException(nameof(item));
        id = Grams(item.Id);
        name = Grams(item.Name);
        iconName = Grams(item.IconName);
        modId = item.ModId.Trim();
        modName = item.ModName.Trim();
        category = item.Category.Trim();
        slot = item.EquipmentSlot.Trim();
        ammoType = item.AmmoType.Trim();
        batteryType = item.BatteryType.Trim();
        tags = Entries(item.Tags);
        liquidQualities = Entries(item.LiquidQualities);
        qualities = Entries(item.CraftingQualities);
        liquids = Entries(item.LiquidContents);
    }

    internal static bool Supports(string field) => field != null && Metrics.ContainsKey(field);

    /// <summary>Returns 0 for matching features and at most 1 for differing features.</summary>
    internal double Difference(ItemFeatureDistance other, string field)
    {
        if (other == null) throw new ArgumentNullException(nameof(other));
        if (field == null || !Metrics.TryGetValue(field, out var metric))
            throw new ArgumentException("Unknown item snapshot field: " + field, nameof(field));
        return ReferenceEquals(this, other) ? 0 : metric(this, other);
    }

    // A total order for resolving equal distances. Use the actual text (not its lossy n-grams),
    // and canonicalized collection order (not source enumeration order). No culture or input index.
    internal int CompareCanonical(ItemFeatureDistance other)
    {
        if (other == null) throw new ArgumentNullException(nameof(other));
        if (ReferenceEquals(this, other)) return 0;
        ItemInfo a = item, b = other.item;
        int cmp;
        if ((cmp = string.CompareOrdinal(a.Id, b.Id)) != 0) return cmp;
        if ((cmp = string.CompareOrdinal(a.Name, b.Name)) != 0) return cmp;
        if ((cmp = string.CompareOrdinal(a.ModId, b.ModId)) != 0) return cmp;
        if ((cmp = string.CompareOrdinal(a.ModName, b.ModName)) != 0) return cmp;
        if ((cmp = string.CompareOrdinal(a.Category, b.Category)) != 0) return cmp;
        if ((cmp = string.CompareOrdinal(a.EquipmentSlot, b.EquipmentSlot)) != 0) return cmp;
        if ((cmp = string.CompareOrdinal(a.IconName, b.IconName)) != 0) return cmp;
        if ((cmp = string.CompareOrdinal(a.IconShape, b.IconShape)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.WearableVisualOffset, b.WearableVisualOffset)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.IconAspect, b.IconAspect)) != 0) return cmp;
        if ((cmp = a.IsVanilla.CompareTo(b.IsVanilla)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.Wearable, b.Wearable)) != 0) return cmp;
        if ((cmp = Nullable.Compare((int?)a.CraftingRoles, (int?)b.CraftingRoles)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.Weight, b.Weight)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.Value, b.Value)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.Condition, b.Condition)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.Count, b.Count)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.RegistryOrder, b.RegistryOrder)) != 0) return cmp;
        if ((cmp = string.CompareOrdinal(a.AmmoType, b.AmmoType)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.AmmoRounds, b.AmmoRounds)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.AmmoMaxRounds, b.AmmoMaxRounds)) != 0) return cmp;
        if ((cmp = string.CompareOrdinal(a.BatteryType, b.BatteryType)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.BatteryCharge, b.BatteryCharge)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.BatteryMaxCharge, b.BatteryMaxCharge)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.LiquidTotal, b.LiquidTotal)) != 0) return cmp;
        if ((cmp = Nullable.Compare(a.LiquidCapacity, b.LiquidCapacity)) != 0) return cmp;
        if ((cmp = CompareEntries(tags, other.tags)) != 0) return cmp;
        if ((cmp = CompareEntries(qualities, other.qualities)) != 0) return cmp;
        if ((cmp = CompareEntries(liquids, other.liquids)) != 0) return cmp;
        return CompareEntries(liquidQualities, other.liquidQualities);
    }

    private static int CompareEntries(KeyValuePair<string, double>[] a, KeyValuePair<string, double>[] b)
    {
        for (int i = 0, count = Math.Min(a.Length, b.Length); i < count; i++)
        {
            int cmp = string.CompareOrdinal(a[i].Key, b[i].Key);
            if (cmp != 0) return cmp;
            cmp = a[i].Value.CompareTo(b[i].Value);
            if (cmp != 0) return cmp;
        }
        return a.Length.CompareTo(b.Length);
    }

    private static double CategoryDistance(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ? 0 : 1;

    // ItemInfo has already converted nonfinite snapshot numbers to missing.
    private static double Number(double? a, double? b) => a.HasValue && b.HasValue
        ? Relative(a.Value, b.Value) : a.HasValue == b.HasValue ? 0 : 1;

    private static double Relative(double a, double b)
    {
        if (a == b) return 0;
        // Opposite signs saturate. Subtracting them first could overflow for finite doubles.
        if ((a < 0) != (b < 0)) return 1;
        return Math.Abs(a - b) / Math.Max(Math.Abs(a), Math.Abs(b));
    }

    private static double RoleDistance(CraftingRole? a, CraftingRole? b)
    {
        if (a == b) return 0;
        if (!a.HasValue || !b.HasValue) return 1;
        uint x = unchecked((uint)a.Value), y = unchecked((uint)b.Value);
        return (double)BitCount(x ^ y) / BitCount(x | y);
    }

    private static int BitCount(uint bits)
    {
        int count = 0;
        while (bits != 0) { bits &= bits - 1; count++; }
        return count;
    }

    // Pack each Unicode code point and adjacent pair into disjoint integer ranges. Unigrams
    // give short names (including single Han characters) a match without word segmentation.
    private static long[] Grams(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Array.Empty<long>();
        string text = value!.Trim().ToUpperInvariant();
        var grams = new long[checked(text.Length * 2 - 1)];
        int count = 0, previous = -1;
        for (int i = 0; i < text.Length; i++)
        {
            int code = text[i];
            if (char.IsSurrogatePair(text, i)) code = char.ConvertToUtf32(text, i++);
            grams[count++] = code;
            if (previous >= 0) grams[count++] = (((long)previous + 1) << 21) | (uint)code;
            previous = code;
        }
        if (count != grams.Length) Array.Resize(ref grams, count);
        Array.Sort(grams);
        return grams;
    }

    // Multiset Dice distance. Sorting at construction makes intersections allocation-free.
    private static double TextDistance(long[] a, long[] b)
    {
        if (a.Length == 0 && b.Length == 0) return 0;
        int i = 0, j = 0, common = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] < b[j]) i++;
            else if (a[i] > b[j]) j++;
            else { common++; i++; j++; }
        }
        return 1 - 2.0 * common / ((double)a.Length + b.Length);
    }

    // ItemInfo provides trimmed keys unique under OrdinalIgnoreCase. A set is a map whose
    // shared keys have identical values, so the same merge also computes its Jaccard distance.
    private static KeyValuePair<string, double>[] Entries(IReadOnlyList<string> keys)
    {
        if (keys.Count == 0) return Array.Empty<KeyValuePair<string, double>>();
        var entries = new KeyValuePair<string, double>[keys.Count];
        for (int i = 0; i < keys.Count; i++) entries[i] = new KeyValuePair<string, double>(keys[i], 0);
        Array.Sort(entries, CompareKeys);
        return entries;
    }

    private static KeyValuePair<string, double>[] Entries(IReadOnlyDictionary<string, double> map)
    {
        if (map.Count == 0) return Array.Empty<KeyValuePair<string, double>>();
        var entries = new KeyValuePair<string, double>[map.Count];
        int i = 0;
        foreach (var pair in map) entries[i++] = pair;
        Array.Sort(entries, CompareKeys);
        return entries;
    }

    private static int CompareKeys(KeyValuePair<string, double> a, KeyValuePair<string, double> b) =>
        StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key);

    // Average penalty across the key union: missing keys cost 1; shared keys cost Relative.
    private static double EntryDistance(KeyValuePair<string, double>[] a, KeyValuePair<string, double>[] b)
    {
        if (a.Length == 0 || b.Length == 0) return a.Length == b.Length ? 0 : 1;
        int i = 0, j = 0, shared = 0;
        double cost = 0;
        while (i < a.Length && j < b.Length)
        {
            int cmp = CompareKeys(a[i], b[j]);
            if (cmp < 0) i++;
            else if (cmp > 0) j++;
            else { cost += Relative(a[i++].Value, b[j++].Value); shared++; }
        }
        double union = (double)a.Length + b.Length - shared;
        return ((union - shared) + cost) / union;
    }
}
