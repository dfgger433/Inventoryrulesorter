using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryRuleSorter;

internal sealed class MaterialRecipeIndex
{
    internal sealed class Recipe
    {
        internal readonly string Result;
        internal readonly double Yield;
        internal readonly IReadOnlyList<string[]> Slots;

        internal Recipe(string result, double yield, IReadOnlyList<string[]> slots) =>
            (Result, Yield, Slots) = (result, yield, slots);
    }

    private readonly Dictionary<string, MaterialFamily> families = new(StringComparer.Ordinal);

    internal MaterialFamily? Find(string id) => families.TryGetValue(id, out var family) ? family : null;

    internal MaterialRecipeIndex(IEnumerable<string> materials, IEnumerable<Recipe> recipes)
    {
        var byResult = recipes.OrderBy(recipe => recipe.Result, StringComparer.Ordinal)
            .ToLookup(recipe => recipe.Result, StringComparer.Ordinal);
        var consumers = byResult.SelectMany(group => group.SelectMany(recipe => recipe.Slots).SelectMany(slot => slot)
                .Distinct(StringComparer.Ordinal).Select(input => (Input: input, Result: group.Key)))
            .ToLookup(pair => pair.Input, pair => pair.Result, StringComparer.Ordinal);

        foreach (string root in materials.Where(id => !byResult.Contains(id)).Distinct(StringComparer.Ordinal)
                     .OrderBy(id => id, StringComparer.Ordinal))
        {
            families[root] = new(root, 1, true);
            var weights = new Dictionary<string, double>(StringComparer.Ordinal) { [root] = 1 };
            var (order, backEdges) = ReachableOrder(root, consumers);
            for (int i = order.Count - 1; i >= 0; i--)
            {
                string result = order[i];
                double best = 0;
                foreach (var recipe in byResult[result])
                {
                    double total = 0;
                    foreach (var slot in recipe.Slots)
                    {
                        // A quality slot accepts alternatives but consumes just one item.
                        double slotWeight = 0;
                        foreach (string input in slot)
                            if (weights.TryGetValue(input, out double weight) && weight > slotWeight &&
                                !backEdges.Contains((input, result))) slotWeight = weight;
                        total = Math.Min(double.MaxValue, total + slotWeight / recipe.Yield);
                    }
                    best = Math.Max(best, total);
                }
                if (best == 0) continue;
                weights[result] = best;
                // Roots are visited by ID, so equal weights retain the earlier ID.
                if (!families.TryGetValue(result, out var prior) || best > prior.Weight)
                    families[result] = new(root, best, false);
            }
        }
    }

    private static (List<string> Order, HashSet<(string From, string To)> BackEdges) ReachableOrder(
        string root, ILookup<string, string> consumers)
    {
        var order = new List<string>();
        var backEdges = new HashSet<(string, string)>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { root };
        var active = new HashSet<string>(StringComparer.Ordinal) { root };
        // Skip edges that revisit the current path, separately for every base material. An
        // explicit stack keeps long modded recipe chains off the call stack.
        var stack = new Stack<(string Id, IEnumerator<string> Next)>();
        stack.Push((root, consumers[root].GetEnumerator()));
        while (stack.Count != 0)
        {
            var (id, next) = stack.Peek();
            if (!next.MoveNext())
            {
                next.Dispose();
                stack.Pop();
                active.Remove(id);
                if (id != root) order.Add(id);
            }
            else if (active.Contains(next.Current)) backEdges.Add((id, next.Current));
            else if (visited.Add(next.Current))
            {
                active.Add(next.Current);
                stack.Push((next.Current, consumers[next.Current].GetEnumerator()));
            }
        }
        return (order, backEdges);
    }
}
