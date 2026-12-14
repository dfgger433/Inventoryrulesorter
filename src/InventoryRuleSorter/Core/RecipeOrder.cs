#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryRuleSorter;

/// <summary>Orders distinct IDs inside one classified group, starting at finished products.</summary>
internal static class RecipeOrder
{
    internal static Dictionary<string, int> Rank(IEnumerable<ItemInfo> visualOrder, bool descending, bool useMaterialFamilies)
    {
        var items = visualOrder.GroupBy(item => item.Id, StringComparer.Ordinal).ToArray();
        var remaining = items.ToDictionary(group => group.Key, _ => 0, StringComparer.Ordinal);
        // Opening a stonefruit can be an item action rather than a recipe. Keep this
        // ordering constraint local to the fruit group without changing recipe data.
        IEnumerable<string> SortConsumers(ItemInfo item) =>
            useMaterialFamilies && item.Id == "stonefruitclosed" && item.MaterialDependencyGroup == "stonefruitopen"
                ? item.RecipeConsumers.Append("stonefruitopen")
                : item.RecipeConsumers;

        var ingredients = items.SelectMany(group => group.SelectMany(SortConsumers)
                .Where(product => product != group.Key && remaining.ContainsKey(product))
                .Distinct(StringComparer.Ordinal).Select(product => (product, input: group.Key)))
            .ToLookup(edge => edge.product, edge => edge.input, StringComparer.Ordinal);
        foreach (var inputs in ingredients)
            foreach (string input in inputs) remaining[input]++;

        // Work backwards: an input becomes available only after its last consumer. Visit
        // a newly released chain before the next independent result, but keep the inputs
        // released together (including interchangeable quality providers) in one block.
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        var pending = new Stack<string[]>();
        int? Tier(ItemInfo item) => useMaterialFamilies ? item.MaterialTier : null;
        var seeds = items.OrderBy(group => Tier(group.First())).ToArray();
        var endpoints = seeds.Where(group => remaining[group.Key] == 0).Select(group => group.First()).ToArray();
        // Without a downstream product in the inventory, equivalent family seeds still
        // form a single batch. Their own production tiers can differ.
        bool IsSeed(ItemInfo item) => useMaterialFamilies && item.MaterialGrouping is { IsRoot: true } root &&
            root.Root == item.MaterialDependencyGroup;
        var anchors = endpoints.Where(IsSeed).Select(item => item.Id).ToArray();
        if (anchors.Length != 0) pending.Push(Similar(anchors, !descending).ToArray());
        foreach (var tier in endpoints.Where(item => !IsSeed(item)).GroupBy(Tier))
            foreach (string id in Similar(tier.Select(item => item.Id), descending)) pending.Push(new[] { id });

        while (remaining.Count != 0)
        {
            if (pending.Count == 0)
            {
                // A recycling loop has no endpoint. Break the loop at the highest known tier.
                string cycle = seeds.Last(group => remaining.ContainsKey(group.Key)).Key;
                pending.Push(new[] { cycle });
            }
            var batch = pending.Pop();
            foreach (string id in batch)
            {
                remaining.Remove(id);
                ranks.Add(id, remaining.Count);
            }
            foreach (string id in batch)
            {
                var ready = new List<string>();
                foreach (string input in ingredients[id])
                    if (remaining.ContainsKey(input) && --remaining[input] == 0) ready.Add(input);
                if (ready.Count != 0) pending.Push(Similar(ready, !descending).ToArray());
            }
        }
        return ranks;
    }

    private static IEnumerable<string> Similar(IEnumerable<string> ids, bool reverse)
    {
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string id in ids) ranks.Add(id, ranks.Count);
        IdSimilarityRanks.Reorder(ranks);
        return ranks.Keys.OrderBy(id => reverse ? -ranks[id] : ranks[id]);
    }
}
