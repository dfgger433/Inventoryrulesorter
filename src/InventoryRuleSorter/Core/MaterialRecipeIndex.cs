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
        internal readonly bool MaterialOutput;

        internal Recipe(string result, double yield, IReadOnlyList<string[]> slots, bool materialOutput = true) =>
            (Result, Yield, Slots, MaterialOutput) = (result, yield, slots, materialOutput);
    }

    private readonly Dictionary<string, MaterialFamily> families = new(StringComparer.Ordinal);

    internal MaterialFamily? Find(string id) => families.TryGetValue(id, out var family) ? family : null;

    internal MaterialRecipeIndex(IEnumerable<string> materials, IEnumerable<Recipe> recipes,
        IReadOnlyDictionary<string, string[]>? anchors = null)
    {
        var byResult = recipes.OrderBy(recipe => recipe.Result, StringComparer.Ordinal)
            .ToLookup(recipe => recipe.Result, StringComparer.Ordinal);
        var consumers = IndexConsumers(byResult.SelectMany(group => group));
        if (anchors != null) IndexAnchoredFamilies(byResult, anchors);

        var anchored = new HashSet<string>(families.Keys, StringComparer.Ordinal);
        foreach (string root in materials.Where(id => !byResult.Contains(id) && !anchored.Contains(id))
                     .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal))
        {
            families[root] = new(root, 1, true);
            var weights = new Dictionary<string, double>(StringComparer.Ordinal) { [root] = 1 };
            var (order, backEdges) = ReachableOrder(root, consumers, anchored);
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

    private void IndexAnchoredFamilies(ILookup<string, Recipe> byResult, IReadOnlyDictionary<string, string[]> anchors)
    {
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        var groups = anchors.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray();
        foreach (var (family, seeds) in groups)
            foreach (string id in seeds)
                if (owners.TryAdd(id, family)) families[id] = new(family, 1, true);

        var materialConsumers = IndexConsumers(byResult.SelectMany(group => group).Where(recipe => recipe.MaterialOutput));
        foreach (var (family, seeds) in groups)
        {
            var ownSeeds = seeds.Where(id => owners[id] == family).ToArray();
            // Walk independently in each direction. Reversing direction mid-walk would pull in
            // unrelated ingredients of downstream products, or unrelated uses of an ancestor.
            Walk(ownSeeds, -1, id => byResult[id].SelectMany(recipe => recipe.Slots).SelectMany(slot => slot));
            Walk(ownSeeds, 1, id => materialConsumers[id]);

            void Walk(string[] roots, int direction, Func<string, IEnumerable<string>> next)
            {
                var visited = new HashSet<string>(roots, StringComparer.Ordinal);
                var queue = new Queue<(string Id, int Steps)>(roots.Select(id => (id, 0)));
                while (queue.Count != 0)
                {
                    var (id, steps) = queue.Dequeue();
                    int distance = steps + 1;
                    foreach (string neighbor in next(id))
                    {
                        if (owners.ContainsKey(neighbor) || !visited.Add(neighbor)) continue;
                        queue.Enqueue((neighbor, distance));
                        // Keep the nearest anchor. Equal distances retain group ID order, with
                        // upstream preferred within the same group when a cycle reaches both ways.
                        if (!families.TryGetValue(neighbor, out var previous) || distance < Math.Abs(previous.RecipeSteps))
                            families[neighbor] = new(family, 0, false, direction * distance);
                    }
                }
            }
        }
    }

    private static ILookup<string, string> IndexConsumers(IEnumerable<Recipe> recipes) => recipes
        .SelectMany(recipe => recipe.Slots.SelectMany(slot => slot).Select(input => (Input: input, recipe.Result)))
        .Distinct().ToLookup(pair => pair.Input, pair => pair.Result, StringComparer.Ordinal);

    private static (List<string> Order, HashSet<(string From, string To)> BackEdges) ReachableOrder(
        string root, ILookup<string, string> consumers, HashSet<string> anchored)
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
            else if (anchored.Contains(next.Current)) continue;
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
