using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace InventoryRuleSorter;

[Flags]
internal enum GroupEdges { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

// Page-local geometry, computed from immutable snapshots. Parent identity is part of each child
// identity, so matching categories in different mods never erase the mod boundary.
internal sealed class OutlinePage
{
    internal static readonly OutlinePage Empty = new();
    internal readonly List<Stroke> Strokes = new();
    internal readonly struct Stroke
    {
        internal readonly int Cell, Depth;
        internal readonly GroupEdges Edge, Insets;
        internal readonly uint Color;
        internal bool Inset => (Insets & Edge) != 0;
        internal Stroke(int cell, int depth, GroupEdges edge, uint color, GroupEdges insets = GroupEdges.None) =>
            (Cell, Depth, Edge, Color, Insets) = (cell, depth, edge, color, insets);
    }

    internal static OutlinePage Build(ItemInfo[] items, SortProfile profile, int columns)
    {
        if (items.Length == 0 || profile.Rules.Count == 0) return Empty;
        if (columns <= 0) throw new ArgumentOutOfRangeException(nameof(columns));
        var page = new OutlinePage();
        var parent = new int[items.Length];
        var parentColors = new uint[items.Length];
        var first = new Stroke?[items.Length * 4];
        var last = new Stroke?[first.Length];
        int depth = 0, groupCount = 1;
        foreach (var rule in profile.Rules)
        {
            var values = new string[items.Length];
            for (int i = 0; i < items.Length; i++) values[i] = Value(items[i], rule, profile);
            Add(values);
            if (groupCount == items.Length) break; // later stages can no longer subdivide this page
        }
        for (int k = 0; k < first.Length; k++)
        {
            if (first[k] is Stroke outer) Join(outer);
            if (last[k] is Stroke inner) Join(inner);
        }
        // Draw parents last so a perpendicular child divider cannot paint over a parent's corner.
        page.Strokes.Sort((a, b) => b.Depth.CompareTo(a.Depth));
        return page;

        void Join(Stroke stroke)
        {
            // A child edge can be inset along the parent and flush along its sibling divider.
            // Shorten both meeting segments to the same corner, including at row breaks.
            var insets = GroupEdges.None;
            for (int side = 0; side < 4; side++)
                if (last[stroke.Cell * 4 + side]?.Depth == stroke.Depth) insets |= (GroupEdges)(1 << side);
            page.Strokes.Add(new(stroke.Cell, stroke.Depth, stroke.Edge, stroke.Color, insets));
        }

        void Add(string[] values)
        {
            var children = new Dictionary<(int Parent, string Key), int>();
            var counts = new int[groupCount];
            var groups = new int[items.Length];
            var colors = new uint[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var key = (parent[i], values[i]);
                if (!children.TryGetValue(key, out int id))
                {
                    children.Add(key, id = children.Count);
                    counts[parent[i]]++;
                }
                groups[i] = id;
                colors[i] = Hash(parentColors[i], values[i]);
            }
            bool splits = depth == 0 || children.Count != groupCount;
            if (splits)
            {
                for (int i = 0; i < groups.Length; i++)
                {
                    if (depth != 0 && counts[parent[i]] < 2) continue;
                    var edges = Edges(groups, i, columns);
                    for (int side = 0; side < 4; side++)
                    {
                        var edge = (GroupEdges)(1 << side);
                        if ((edges & edge) == 0) continue;
                        int index = i * 4 + side;
                        if (first[index] == null) first[index] = new(i, depth, edge, colors[i]);
                        // Co-incident levels share this edge. Keep the outermost and innermost strokes;
                        // every intermediate partition still gets its primary line where it divides siblings.
                        else last[index] = new(i, depth, edge, colors[i]);
                    }
                }
            }
            depth++;
            parentColors = colors;
            parent = groups;
            groupCount = children.Count;
        }
    }

    internal static GroupEdges Edges<T>(IReadOnlyList<T> keys, int index, int columns)
    {
        var equal = EqualityComparer<T>.Default;
        T key = keys[index];
        GroupEdges edges = GroupEdges.None;
        if (index % columns == 0 || !equal.Equals(keys[index - 1], key)) edges |= GroupEdges.Left;
        if ((index + 1) % columns == 0 || index + 1 == keys.Count || !equal.Equals(keys[index + 1], key)) edges |= GroupEdges.Right;
        if (index < columns || !equal.Equals(keys[index - columns], key)) edges |= GroupEdges.Top;
        if (index + columns >= keys.Count || !equal.Equals(keys[index + columns], key)) edges |= GroupEdges.Bottom;
        return edges;
    }

    // Equivalence (not rank order) for the fields compared by RuleSorter. Explicit text priorities,
    // descending direction and contextual ID ranks affect order only, not which values tie.
    internal static string Value(ItemInfo item, SortRule rule, SortProfile profile) => rule.Kind switch
    {
        RuleKind.ModName => item.IsVanilla ? "V" : "M" + Part(Text(item.ModName)) + Text(item.ModId),
        RuleKind.Category => Text(item.Category),
        RuleKind.EquipmentSlot => Text(item.EquipmentSlot),
        RuleKind.Group => Number(rule.GroupRank(item, profile)),
        RuleKind.Id or RuleKind.IdCluster or RuleKind.IdSimilarity => Text(item.Id),
        RuleKind.Name => Text(item.Name),
        RuleKind.Weight => Number(item.Weight), RuleKind.Value => Number(item.Value),
        RuleKind.Condition => Number(item.Condition), RuleKind.Count => Number(item.Count),
        RuleKind.RegistryOrder => Number(item.RegistryOrder), RuleKind.AmmoRounds => Number(item.AmmoRounds),
        RuleKind.AmmoMaxRounds => Number(item.AmmoMaxRounds), RuleKind.BatteryCharge => Number(item.BatteryCharge),
        RuleKind.BatteryMaxCharge => Number(item.BatteryMaxCharge), RuleKind.LiquidTotal => Number(item.LiquidTotal),
        RuleKind.LiquidCapacity => Number(item.LiquidCapacity), RuleKind.LiquidContents => Liquids(item),
        RuleKind.ContainerGroup => item.IsContainer ? "storage:" + Number(item.ContainerCapacity) : "other",
        RuleKind.LiquidContainerGroup => item.IsLiquidContainer ?
            "liquid:" + Part(Number(item.LiquidCapacity)) + Part(Number(item.LiquidTotal)) + LiquidIds(item) : "other",
        // Families still affect sort order but do not divide a slot's outline.
        RuleKind.MaterialRecipe => item.MaterialGrouping?.Root ?? "",
        RuleKind.VisualSimilarity => VisualClassification.GetOutlineKey(item, rule.Distance, profile),
        _ => throw new ArgumentOutOfRangeException(nameof(rule))
    };

    private static string Text(string value) => string.IsNullOrWhiteSpace(value) ? "" : value.ToUpperInvariant();
    private static string Number(double? value) => value == 0 ? "0" : value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
    private static string Part(string value) => value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value;
    private static string Liquids(ItemInfo item)
    {
        if (item.LiquidTypeIds.Count == 0) return item.LiquidTotal == 0 ? "empty" : "unknown";
        var key = new StringBuilder("Q");
        foreach (string quality in item.LiquidQualities) key.Append(Part(Text(quality)));
        return key.Append('I').Append(LiquidIds(item)).ToString();
    }

    private static string LiquidIds(ItemInfo item)
    {
        var key = new StringBuilder();
        foreach (string id in item.LiquidTypeIds) key.Append(Part(Text(id)));
        return key.ToString();
    }

    internal static uint Hash(uint parent, string value)
    {
        uint hash = (2166136261u ^ parent) * 16777619u;
        foreach (char c in value) hash = unchecked((hash ^ c) * 16777619u);
        return hash;
    }
}

internal sealed class OutlinePageCache
{
    private SortProfile? profile;
    private object? rows;
    private int start, count, columns;
    private OutlinePage page = OutlinePage.Empty;

    internal OutlinePage Get<T>(SortProfile current, IReadOnlyList<T> visible, int first, int length, int width,
        Func<T, ItemInfo> describe)
    {
        if (current.Rules.Count == 0 || length == 0) return OutlinePage.Empty;
        if (!ReferenceEquals(profile, current) || !ReferenceEquals(rows, visible) ||
            first != start || length != count || width != columns)
        {
            var items = new ItemInfo[length];
            for (int i = 0; i < length; i++) items[i] = describe(visible[first + i]);
            page = OutlinePage.Build(items, current, width);
            (profile, rows, start, count, columns) = (current, visible, first, length, width);
        }
        return page;
    }

    internal void Clear() { rows = null; profile = null; page = OutlinePage.Empty; }
}
