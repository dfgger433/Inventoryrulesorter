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
        internal readonly IReadOnlyList<string[]> TierSlots;
        internal readonly IReadOnlyList<string[]> GroupSlots;
        internal readonly bool MaterialOutput;

        internal Recipe(string result, double yield, IReadOnlyList<string[]> slots, bool materialOutput = true,
            IReadOnlyList<string[]>? tierSlots = null, IReadOnlyList<string[]>? groupSlots = null) =>
            (Result, Yield, Slots, MaterialOutput, TierSlots, GroupSlots) =
                (result, yield, slots, materialOutput, tierSlots ?? slots, groupSlots ?? tierSlots ?? slots);
    }

    private readonly Dictionary<string, MaterialFamily> families = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MaterialFamily> firstTier = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> dependencyGroups = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int?> tiers;
    private readonly ISet<string>? batteryGroup;
    private readonly ILookup<string, string> consumedBy;
    private readonly List<string> diagnosticLines = new();

    internal MaterialFamily? Find(string id) => families.TryGetValue(id, out var family) ? family : null;
    internal MaterialFamily? FindFirstTier(string id) => firstTier.TryGetValue(id, out var family) ? family : null;
    internal string? FindDependencyGroup(string id) =>
        dependencyGroups.TryGetValue(id, out var group) ? group : null;
    // A present key with no level is a material whose producing routes could not be resolved.
    internal (bool IsMaterial, int? Level) FindTier(string id) =>
        tiers.TryGetValue(id, out int? level) ? (true, level) : (false, null);
    internal IReadOnlyDictionary<string, string> DependencyGroups => dependencyGroups;
    internal IReadOnlyDictionary<string, int?> Tiers => tiers;
    internal IReadOnlyList<string> DiagnosticLines => diagnosticLines;

    internal ItemInfo Apply(ItemInfo item) => item.WithMaterialFamily(Find(item.Id), FindFirstTier(item.Id),
        FindTier(item.Id), FindDependencyGroup(item.Id), consumedBy[item.Id], batteryGroup?.Contains(item.Id) == true);

    internal MaterialRecipeIndex(IEnumerable<string> materials, IEnumerable<Recipe> recipes,
        IReadOnlyDictionary<string, string[]>? anchors = null, IEnumerable<string>? tierMaterials = null,
        ISet<string>? ungrouped = null, IReadOnlyDictionary<string, string>? fixedGroups = null,
        ISet<string>? batteryGroup = null)
    {
        var byResult = recipes.OrderBy(recipe => recipe.Result, StringComparer.Ordinal)
            .ToLookup(recipe => recipe.Result, StringComparer.Ordinal);
        var materialIds = new HashSet<string>(materials, StringComparer.Ordinal);
        tiers = IndexTiers(tierMaterials ?? materialIds, byResult);
        // Keep the recipe edges and downstream levels, but batteries are a purpose group, not a material family.
        this.batteryGroup = batteryGroup;
        if (batteryGroup != null)
            foreach (string id in batteryGroup) tiers.Remove(id);
        if (fixedGroups != null)
            foreach (var (id, group) in fixedGroups) dependencyGroups[id] = group;
        // Compute levels through all products first. Consumption alone does not qualify
        // a complex product as a material, except for explicit visual overrides.
        foreach (var routes in byResult)
            if (tiers.TryGetValue(routes.Key, out int? level) && level >= 2 && !routes.Any(r => r.MaterialOutput) &&
                ungrouped?.Contains(routes.Key) != true && !dependencyGroups.ContainsKey(routes.Key))
                tiers.Remove(routes.Key);
        IndexFirstTier(byResult, anchors);
        // Keep all solid products for ordering, including tools and equipment. Only material
        // products may extend a material family.
        consumedBy = byResult.SelectMany(group => group.SelectMany(recipe => recipe.TierSlots)
            .SelectMany(slot => slot).Distinct(StringComparer.Ordinal).Select(id => (id, group.Key)))
            .ToLookup(pair => pair.id, pair => pair.Key, StringComparer.Ordinal);
        // The visual dependency graph follows material-output recipes only, so a tool or
        // unrelated finished object cannot bridge two material families. The historical
        // family index below still walks every recipe for compatibility.
        var materialRecipes = byResult.SelectMany(group => group).Where(recipe => recipe.MaterialOutput).ToArray();
        IndexDependencyGroups(materialRecipes, anchors, ungrouped);
        // Previously authored standalone rules still use the historical recursive index.
        var consumers = IndexConsumers(byResult.SelectMany(group => group));
        if (anchors != null) IndexAnchoredFamilies(byResult, anchors);

        var anchored = new HashSet<string>(families.Keys, StringComparer.Ordinal);
        foreach (string root in materialIds.Where(id => !byResult.Contains(id) && !anchored.Contains(id))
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

    // The visual group of a material is built from pure single-material recipe chains first,
    // then extended only by multi-slot material recipes whose inputs all belong to the same
    // family. Composite recipes that combine different material families never bridge them.
    private void IndexDependencyGroups(IEnumerable<Recipe> recipes, IReadOnlyDictionary<string, string[]>? anchors,
        ISet<string>? ungrouped)
    {
        var anchorBySeed = new Dictionary<string, string>(StringComparer.Ordinal);
        var pureNeighbors = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        // At this point dependencyGroups contains only fixed groups, never ordinary anchors.
        bool Excluded(string id) => !tiers.ContainsKey(id) || ungrouped?.Contains(id) == true ||
            dependencyGroups.ContainsKey(id);
        void Add(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            pureNeighbors.TryAdd(id, new HashSet<string>(StringComparer.Ordinal));
        }
        void Connect(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right) ||
                StringComparer.Ordinal.Equals(left, right)) return;
            Add(left);
            Add(right);
            pureNeighbors[left].Add(right);
            pureNeighbors[right].Add(left);
        }

        if (anchors != null)
        {
            foreach (var pair in anchors.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                string? first = null;
                foreach (string id in pair.Value)
                {
                    if (string.IsNullOrWhiteSpace(id) || Excluded(id)) continue;
                    Add(id);
                    anchorBySeed.TryAdd(id, pair.Key);
                    if (first == null) first = id;
                    else Connect(first, id);
                }
            }
        }

        var materialRecipes = recipes.ToArray();
        var compositeRecipes = new List<Recipe>();
        foreach (var recipe in materialRecipes)
        {
            var slots = recipe.GroupSlots;
            if (slots.Count == 0 || slots.Any(slot => slot.Length == 0)) continue;
            // Skip the whole route before connecting either end. Dropping just one input
            // would turn a mixed recipe into a false single-material chain.
            if (Excluded(recipe.Result) || slots.Any(slot => slot.Any(Excluded))) continue;

            // Case 1: Every slot takes the exact same single item ID.
            if (slots[0].Length == 1 && slots.All(slot => slot.Length == 1 && StringComparer.Ordinal.Equals(slot[0], slots[0][0])))
            {
                string input = slots[0][0];
                if (anchorBySeed.TryGetValue(recipe.Result, out string? resAnchor) &&
                    anchorBySeed.TryGetValue(input, out string? inAnchor) &&
                    !StringComparer.Ordinal.Equals(resAnchor, inAnchor))
                {
                    diagnosticLines.Add($"skip-opposing-anchor: {recipe.Result}({resAnchor}) <= {input}({inAnchor})");
                    continue;
                }
                Connect(recipe.Result, input);
                continue;
            }

            // Case 2: Every option in every slot belongs to the same explicit anchor (e.g., foliage quality).
            string? sharedAnchor = null;
            bool allSameAnchor = true;
            foreach (string[] slot in slots)
            {
                foreach (string id in slot)
                {
                    if (!anchorBySeed.TryGetValue(id, out string? anchor))
                    {
                        allSameAnchor = false;
                        break;
                    }
                    sharedAnchor ??= anchor;
                    if (!StringComparer.Ordinal.Equals(sharedAnchor, anchor))
                    {
                        allSameAnchor = false;
                        break;
                    }
                }
                if (!allSameAnchor) break;
            }
            if (allSameAnchor && sharedAnchor != null)
            {
                if (anchorBySeed.TryGetValue(recipe.Result, out string? resAnchor) &&
                    !StringComparer.Ordinal.Equals(resAnchor, sharedAnchor))
                {
                    diagnosticLines.Add($"skip-opposing-anchor: {recipe.Result}({resAnchor}) <= anchor:{sharedAnchor}");
                    continue;
                }
                foreach (string id in slots[0]) Connect(recipe.Result, id);
                continue;
            }

            compositeRecipes.Add(recipe);
        }

        if (pureNeighbors.Count > 0)
        {
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            foreach (string start in pureNeighbors.Keys.OrderBy(id => id, StringComparer.Ordinal))
            {
                if (!assigned.Add(start)) continue;
                var component = new List<string>();
                var queue = new Queue<string>();
                queue.Enqueue(start);
                while (queue.Count != 0)
                {
                    string id = queue.Dequeue();
                    component.Add(id);
                    foreach (string next in pureNeighbors[id])
                        if (assigned.Add(next)) queue.Enqueue(next);
                }

                // A single node has nothing to be grouped with; it stays in the ungrouped band.
                if (component.Count < 2) continue;

                var present = component.Where(anchorBySeed.ContainsKey)
                    .Select(id => anchorBySeed[id]).Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();
                if (present.Length == 0)
                {
                    string group = PickGroupName(component);
                    foreach (string id in component) dependencyGroups[id] = group;
                    continue;
                }
                if (present.Length == 1)
                {
                    foreach (string id in component) dependencyGroups[id] = present[0];
                    continue;
                }
                // Opposing anchors in one pure component: split by nearest anchor.
                var distances = present.ToDictionary(family => family,
                    family => Distances(family, pureNeighbors, anchorBySeed, component), StringComparer.Ordinal);
                foreach (string id in component)
                {
                    string best = present[0];
                    int bestDistance = distances[best][id];
                    for (int i = 1; i < present.Length; i++)
                    {
                        int distance = distances[present[i]][id];
                        if (distance < bestDistance)
                        {
                            best = present[i];
                            bestDistance = distance;
                        }
                    }
                    dependencyGroups[id] = best;
                }
            }
        }

        // Phase 2: Same-family closure. Attach composite material recipes whose inputs ALL belong
        // to one single established family, and merge unanchored pure sub-chains that are fed
        // exclusively by one external family.
        var anchoredGroups = new HashSet<string>(anchorBySeed.Values, StringComparer.Ordinal);
        bool changed = true;
        while (changed)
        {
            changed = false;
            // 2a: Attach ungrouped results whose composite recipes all point to one family.
            foreach (var group in compositeRecipes.GroupBy(r => r.Result, StringComparer.Ordinal))
            {
                string result = group.Key;
                if (dependencyGroups.ContainsKey(result) || anchorBySeed.ContainsKey(result)) continue;
                var candidateFamilies = new HashSet<string>(StringComparer.Ordinal);
                foreach (var recipe in group)
                {
                    if (TryGetUniformInputFamily(recipe, null, out string? family))
                        candidateFamilies.Add(family!);
                }
                if (candidateFamilies.Count == 1)
                {
                    string family = candidateFamilies.First();
                    dependencyGroups[result] = family;
                    diagnosticLines.Add($"same-family-attach: {result} -> {family}");
                    changed = true;
                }
            }

            // 2b: Merge unanchored pure sub-groups fed exclusively by a single external family.
            var currentGroups = dependencyGroups.Values.Distinct(StringComparer.Ordinal)
                .Where(g => !anchoredGroups.Contains(g)).OrderBy(g => g, StringComparer.Ordinal).ToArray();
            foreach (string subGroup in currentGroups)
            {
                var externalFamilies = new HashSet<string>(StringComparer.Ordinal);
                foreach (var recipe in compositeRecipes)
                {
                    if (!dependencyGroups.TryGetValue(recipe.Result, out string? resultGroup) ||
                        !StringComparer.Ordinal.Equals(resultGroup, subGroup)) continue;
                    if (TryGetUniformInputFamily(recipe, subGroup, out string? external))
                        externalFamilies.Add(external!);
                }
                if (externalFamilies.Count == 1)
                {
                    string target = externalFamilies.First();
                    var members = dependencyGroups.Where(pair => StringComparer.Ordinal.Equals(pair.Value, subGroup))
                        .Select(pair => pair.Key).ToArray();
                    foreach (string id in members) dependencyGroups[id] = target;
                    diagnosticLines.Add($"same-family-merge: {subGroup} ({string.Join(", ", members)}) -> {target}");
                    changed = true;
                }
            }
        }

        // Record composite recipes that intentionally stayed unmerged for debug logs.
        foreach (var recipe in compositeRecipes)
        {
            if (TryGetUniformInputFamily(recipe, null, out _)) continue;
            string slotSummary = string.Join(" + ", recipe.GroupSlots.Select(slot =>
            {
                string label = slot.Length == 1 ? slot[0] : "[" + string.Join("|", slot.Take(3)) + (slot.Length > 3 ? "..." : "") + "]";
                var fams = slot.Select(id => dependencyGroups.TryGetValue(id, out var g) ? g : "-").Distinct(StringComparer.Ordinal);
                return $"{label}({string.Join("/", fams)})";
            }));
            string resGroup = dependencyGroups.TryGetValue(recipe.Result, out var rg) ? rg : "<ungrouped>";
            diagnosticLines.Add($"composite-not-bridged: {recipe.Result} [{resGroup}] <= {slotSummary}");
        }

        string PickGroupName(List<string> component) => component
            .OrderBy(id => tiers.TryGetValue(id, out int? tier) && tier.HasValue ? tier.Value : int.MaxValue)
            .ThenBy(id => id, StringComparer.Ordinal)
            .First();

        bool TryGetUniformInputFamily(Recipe recipe, string? selfGroup, out string? family)
        {
            family = null;
            if (recipe.GroupSlots.Count == 0) return false;
            foreach (string[] slot in recipe.GroupSlots)
            {
                if (slot.Length == 0) return false;
                foreach (string id in slot)
                {
                    if (!dependencyGroups.TryGetValue(id, out string? memberGroup)) return false;
                    if (selfGroup != null && StringComparer.Ordinal.Equals(memberGroup, selfGroup)) continue;
                    family ??= memberGroup;
                    if (!StringComparer.Ordinal.Equals(family, memberGroup)) return false;
                }
            }
            return family != null;
        }

        static Dictionary<string, int> Distances(string family, Dictionary<string, HashSet<string>> graph,
            Dictionary<string, string> seeds, List<string> scoped)
        {
            var distance = new Dictionary<string, int>(StringComparer.Ordinal);
            var queue = new Queue<string>();
            foreach (var (id, owner) in seeds)
                if (StringComparer.Ordinal.Equals(owner, family)) { distance[id] = 0; queue.Enqueue(id); }
            while (queue.Count != 0)
            {
                string id = queue.Dequeue();
                int next = distance[id] + 1;
                foreach (string neighbor in graph[id])
                {
                    if (distance.ContainsKey(neighbor)) continue;
                    distance[neighbor] = next;
                    queue.Enqueue(neighbor);
                }
            }
            foreach (string id in scoped) distance.TryAdd(id, int.MaxValue);
            return distance;
        }
    }

    private static Dictionary<string, int?> IndexTiers(IEnumerable<string> candidates, ILookup<string, Recipe> byResult)
    {
        var materials = new HashSet<string>(candidates, StringComparer.Ordinal);
        var levels = new Dictionary<string, int>(StringComparer.Ordinal);
        var recipes = byResult.SelectMany(group => group).ToArray();
        var consumers = recipes.SelectMany(recipe => recipe.TierSlots.SelectMany(slot => slot)
            .Select(id => (Id: id, Recipe: recipe))).Distinct().ToLookup(pair => pair.Id, pair => pair.Recipe, StringComparer.Ordinal);
        var pending = new Queue<Recipe>(recipes);
        var queued = new HashSet<Recipe>(recipes);
        foreach (string id in materials.Concat(consumers.Select(group => group.Key)))
            if (!byResult.Contains(id)) levels[id] = 0;

        // Use the cheapest producing route. Start with known raw inputs and only lower a
        // level when a better route becomes available, so recycling cannot bootstrap itself.
        while (pending.Count > 0)
        {
            var recipe = pending.Dequeue();
            queued.Remove(recipe);
            int highestInput = 0;
            bool canMake = true;
            foreach (var slot in recipe.TierSlots)
            {
                int lowest = int.MaxValue;
                foreach (string id in slot)
                    if (levels.TryGetValue(id, out int level)) lowest = Math.Min(lowest, level);
                if (lowest == int.MaxValue)
                {
                    canMake = false;
                    break;
                }
                highestInput = Math.Max(highestInput, lowest);
            }
            if (!canMake) continue;

            // Repeated units (including overlapping quality and specific slots) are one
            // material if the same item can satisfy every slot at the chosen tier.
            bool singleKind = recipe.TierSlots.Count > 0 && recipe.TierSlots[0].Any(id =>
                levels.TryGetValue(id, out int level) && level <= highestInput &&
                recipe.TierSlots.All(slot => Array.IndexOf(slot, id) >= 0));
            int next = Math.Max(highestInput + 1, singleKind ? 1 : 2);
            if (levels.TryGetValue(recipe.Result, out int previous) && previous <= next) continue;
            levels[recipe.Result] = next;
            foreach (var consumer in consumers[recipe.Result])
                if (queued.Add(consumer)) pending.Enqueue(consumer);
        }

        materials.UnionWith(byResult.Where(group => group.Any(recipe => recipe.MaterialOutput)).Select(group => group.Key));
        return materials.ToDictionary(id => id, id => levels.TryGetValue(id, out int level) ? (int?)level : null,
            StringComparer.Ordinal);
    }

    private void IndexFirstTier(ILookup<string, Recipe> byResult, IReadOnlyDictionary<string, string[]>? anchors)
    {
        var anchorById = new Dictionary<string, string>(StringComparer.Ordinal);
        if (anchors != null)
            foreach (var (family, seeds) in anchors.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                foreach (string id in seeds) anchorById.TryAdd(id, family);

        var usedFamilies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var recipes in byResult)
        {
            if (anchorById.ContainsKey(recipes.Key)) continue;
            string? root = null;
            var rawInputs = new HashSet<string>(StringComparer.Ordinal);
            foreach (var recipe in recipes)
            {
                // Every consumed solid slot and every alternate recipe must resolve to the same
                // raw material. Repeated units and substitutes in an explicit family count once.
                if (!recipe.MaterialOutput || recipe.Slots.Count == 0 || !recipe.Slots.All(IsSameRawMaterial))
                {
                    root = null;
                    break;
                }
            }
            if (root == null) continue;
            firstTier.Add(recipes.Key, new(root, 0, false));
            usedFamilies.Add(root);
            foreach (string id in rawInputs) firstTier.TryAdd(id, new(root, 1, true));

            bool IsSameRawMaterial(string[] options)
            {
                if (options.Length == 0) return false;
                foreach (string id in options)
                {
                    if (!anchorById.TryGetValue(id, out string? family))
                    {
                        if (byResult.Contains(id)) return false;
                        family = id;
                    }
                    root ??= family;
                    if (!string.Equals(root, family, StringComparison.Ordinal)) return false;
                    rawInputs.Add(id);
                }
                return true;
            }
        }
        foreach (var (id, family) in anchorById)
            if (usedFamilies.Contains(family)) firstTier.TryAdd(id, new(family, 1, true));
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
