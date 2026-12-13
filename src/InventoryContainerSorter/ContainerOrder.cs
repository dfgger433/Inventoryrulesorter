using System;
using System.Collections.Generic;
using System.Linq;
using InventoryRuleSorter;

namespace InventoryContainerSorter;

// Keep instance IDs, not definition IDs or strong references to items that might leave the container.
internal sealed class ContainerOrder
{
    private readonly Dictionary<int, int> ranks = new();

    internal static ContainerOrder Create<T>(IEnumerable<T> items, Func<T, InventoryRuleSorter.ItemInfo> describe,
        Func<T, int> identity, bool reverse, SortProfile? profile = null)
    {
        var sorted = InventorySortApi.Sort(items, describe, profile);
        var order = new ContainerOrder();
        for (int i = 0; i < sorted.Count; i++)
            order.ranks.Add(identity(sorted[i]), reverse ? sorted.Count - 1 - i : i);
        return order;
    }

    // New entries from a native refresh stay in native order after the surviving sorted entries.
    internal int[] Permutation(IReadOnlyList<int> ids) => Enumerable.Range(0, ids.Count)
        .OrderBy(i => ranks.TryGetValue(ids[i], out int rank) ? rank : int.MaxValue).ToArray();
}
