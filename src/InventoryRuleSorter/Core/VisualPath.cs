#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryRuleSorter;

/// <summary>Ranks a single prefix tie. The objective is the sum of adjacent JS distances, not a pairwise sort comparator.</summary>
internal static class VisualPath
{
    private const int ExactLimit = 10;

    internal static void Rank(List<ItemInfo> items, SimilarityScript script, SortProfile profile,
        Dictionary<ItemInfo, (VisualClassification Group, int Path)> ranks, bool descending)
    {
        // A scorer can only see pairs within one hard group of this prefix tie.
        foreach (var group in items.Distinct().GroupBy(item => VisualClassification.From(item, script, profile)))
        {
            RankGroup(group, script, ranks);
            if (group.Count() > 1 && group.Key.UsesRecipeOrder && script.HasItemClassifier)
            {
                var visual = group.OrderBy(item => ranks[item].Path).ThenBy(item => item.Id, StringComparer.Ordinal);
                var ordered = RecipeOrder.Rank(visual, descending, group.Key.UsesMaterialFamilies);
                foreach (var item in group) ranks[item] = (group.Key, ordered[item.Id]);
            }
        }
    }

    private static void RankGroup(IGrouping<VisualClassification, ItemInfo> group, SimilarityScript script,
        Dictionary<ItemInfo, (VisualClassification Group, int Path)> ranks)
    {
        if (group.Count() == 1) { ranks[group.First()] = (group.Key, 0); return; }
        var snapshots = group.Select(item => (item, features: new ItemFeatureDistance(item))).ToArray();
        Array.Sort(snapshots, (a, b) => a.features.CompareCanonical(b.features));
        var types = new List<ItemFeatureDistance>();
        var members = new List<List<ItemInfo>>();
        foreach (var (item, features) in snapshots)
        {
            int index = types.FindIndex(existing => script.Equivalent(existing, features));
            if (index < 0) { index = types.Count; types.Add(features); members.Add(new List<ItemInfo>()); }
            members[index].Add(item);
        }
        int[] path = types.Count <= ExactLimit ? ShortestPath(types, script) : NearestNeighbor(types, script);
        // Reversing an open path costs the same. Pick a canonical orientation before applying Descending.
        if (path[0] > path[path.Length - 1]) Array.Reverse(path);
        for (int i = 0; i < path.Length; i++)
            foreach (var item in members[path[i]]) ranks[item] = (group.Key, i);
    }

    // Held–Karp with free endpoints. Normalize costs to avoid overflow when summing legal, large JS weights.
    private static int[] ShortestPath(List<ItemFeatureDistance> types, SimilarityScript script)
    {
        int n = types.Count, masks = 1 << n;
        var edge = new double[n, n];
        double scale = 0;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < i; j++)
                scale = Math.Max(scale, edge[i, j] = edge[j, i] = script.Evaluate(types[i], types[j]));
        if (scale == 0) return Enumerable.Range(0, n).ToArray();
        var cost = new double[masks, n];
        var prev = new int[masks, n];
        for (int mask = 1; mask < masks; mask++)
            for (int end = 0; end < n; end++)
            {
                if ((mask & (1 << end)) == 0) continue;
                int rest = mask ^ (1 << end);
                if (rest == 0) continue;
                double best = double.PositiveInfinity;
                for (int j = 0; j < n; j++)
                {
                    if ((rest & (1 << j)) == 0) continue;
                    double candidate = cost[rest, j] + edge[j, end] / scale;
                    if (candidate < best) { best = candidate; prev[mask, end] = j; }
                }
                cost[mask, end] = best;
            }
        int full = masks - 1, last = 0;
        for (int i = 1; i < n; i++) if (cost[full, i] < cost[full, last]) last = i;
        var path = new int[n];
        for (int pos = n - 1; pos >= 0; pos--)
        {
            path[pos] = last;
            int next = prev[full, last]; full ^= 1 << last; last = next;
        }
        return path;
    }

    // Full catalogs must not allocate an exponential DP table or a dense distance matrix.
    private static int[] NearestNeighbor(List<ItemFeatureDistance> types, SimilarityScript script)
    {
        var path = new int[types.Count];
        var used = new bool[path.Length];
        used[0] = true;
        for (int i = 1; i < path.Length; i++)
        {
            var last = types[path[i - 1]];
            double best = double.PositiveInfinity;
            int next = -1;
            for (int j = 0; j < path.Length; j++)
            {
                if (used[j]) continue;
                double cost = script.Evaluate(last, types[j]);
                if (cost < best) { best = cost; next = j; }
            }
            path[i] = next; used[next] = true;
        }
        return path;
    }
}
