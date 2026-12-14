using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace InventoryRuleSorter;

/// <summary>Binds membership queries and owns caches for exactly one immutable profile.</summary>
internal sealed class CustomTagMatcher
{
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    private readonly Dictionary<string, Plan> tags = new(Names);
    private readonly Dictionary<RuleGroup, Plan> groups = new();
    private delegate bool Predicate(ItemInfo item, bool defer);

    internal CustomTagMatcher(SortProfile profile)
    {
        // The path and legacy label must share a single dependency node and snapshot cache.
        var plans = new List<Plan>();
        void Register(CustomTag tag)
        {
            var plan = new Plan($"custom:{tag.Name}", tag);
            void Alias(string key)
            {
                if (!tags.TryAdd(key, plan) && tags[key] != plan)
                    throw new ArgumentException($"Duplicate custom tag '{key}'.");
            }
            if (BuiltInTags.Find(tag.Reference) == null) Alias(tag.Name);
            Alias(tag.Reference);
            if (tag.Reference.StartsWith(BuiltInTags.ScriptPrefix, StringComparison.Ordinal))
            {
                Alias(BuiltInTags.LegacyPrefix + tag.Reference.Substring(BuiltInTags.ScriptPrefix.Length));
                Alias(BuiltInTags.CandidatePrefix + tag.Reference.Substring(BuiltInTags.ScriptPrefix.Length));
            }
            plans.Add(plan);
        }
        foreach (var tag in profile.CustomTags) Register(tag);
        foreach (var tag in BuiltInTags.Definitions)
            if (!tags.ContainsKey(tag.Reference)) Register(tag);
        foreach (var plan in plans)
        {
            var tag = plan.Tag!;
            if (BuiltInTags.Find(tag.Reference) is not { } original) continue;
            // An existing player tag can already have a newly introduced stock label.
            tags.TryAdd(tag.Name, plan);
            tags.TryAdd(original.Name, plan);
            tags.TryAdd(BuiltInTags.LegacyName(original), plan);
            if (original.Reference == BuiltInTags.VisualPath) tags.TryAdd(BuiltInTags.LegacyVisual, plan);
        }
        foreach (var rule in profile.Rules)
            foreach (var group in rule.Groups)
                if (!groups.ContainsKey(group))
                    groups.Add(group, new Plan($"rulegroup:{rule.DisplayName ?? "(unnamed)"}/{group.Name}"));

        var rules = profile.Rules.Where(r => r.DisplayName != null).ToLookup(r => r.DisplayName!, Names);
        foreach (var plan in plans)
        {
            if (plan.Tag?.Condition is { } condition) BindScript(plan, condition, rules);
            if (plan.Tag?.Distance is { } visual)
                foreach (string reference in visual.References) Bind(plan, reference, rules);
        }
        Func<ItemInfo, string, bool> deferredTags = (item, name) => tags.TryGetValue(name, out var tag) && Resolve(tag, item, true);
        foreach (var pair in groups)
        {
            var group = pair.Key;
            var plan = pair.Value;
            if (group.Condition != null) BindScript(plan, group.Condition, rules);
            else
            {
                foreach (var field in group.Match)
                {
                    if (field.Key == RuleMatchField.CustomTag)
                    {
                        // Standalone match-based rules can name a tag that has not been defined yet.
                        foreach (var name in field.Value)
                            if (tags.TryGetValue(name, out var tag))
                            {
                                if (tag.Tag?.Distance != null) throw new ArgumentException($"{plan.Name}: visual tag '{name}' requires VisualSimilarity.");
                                plan.Dependencies.Add(tag);
                            }
                    }
                    else plan.Uses |= InputFor(field.Key);
                }
                plan.Body = (item, defer) => group.MatchesFields(item, defer ? deferredTags : Matches);
            }
        }
        ValidateGraph(plans.Concat(groups.Values));
    }

    internal bool Matches(ItemInfo item, string name) => tags.TryGetValue(name, out var plan) && Evaluate(plan, item);
    internal bool Matches(ItemInfo item, RuleGroup group) => Evaluate(groups[group], item);

    private void BindScript(Plan plan, DynamicTagCondition condition, ILookup<string, SortRule> rules)
    {
        var predicates = new Dictionary<string, Predicate>(StringComparer.Ordinal);
        foreach (var reference in condition.References)
        {
            if (condition.RegexFilters.TryGetValue(reference, out var regex))
            {
                // An unscoped regex includes display names, which are snapshot-local. For a
                // single definition field compare its exact spelling (inline regex flags can matter).
                plan.Uses |= regex.Field.HasValue ? InputFor(regex.Field.Value) | Inputs.ExactText : Inputs.Runtime;
                predicates.Add(reference, (item, _) => regex.Matches(item));
            }
            else predicates.Add(reference, Bind(plan, reference, rules));
        }
        // A standard JS function can read any field, including the state of individual stacks.
        if (condition.UsesItemSnapshot) plan.Uses |= Inputs.Runtime;
        plan.Body = (item, defer) => condition.Evaluate(item, reference => predicates[reference](item, defer));
    }

    private Predicate Bind(Plan plan, string reference, ILookup<string, SortRule> rules)
    {
        int colon = reference.IndexOf(':');
        string value = colon < 0 ? string.Empty : reference.Substring(colon + 1);
        string kind = colon < 0 ? string.Empty : reference.Substring(0, colon).ToLowerInvariant();
        ArgumentException Invalid(string reason, string key = "tag.invalidReference") =>
            SortDiagnostic.Describe(new ArgumentException($"{plan.Name}, reference '{reference}': {reason}."), key, value);
        switch (kind)
        {
            case "textids":
                var ids = new HashSet<string>(RegexItemFilter.Lines(value).Select(line => line.Trim()), Names);
                return (item, _) => ids.Contains(item.Id);
            case "quality":
                plan.Uses |= Inputs.Quality;
                return (item, _) => item.CraftingQualities.ContainsKey(value);
            case "has" when Names.Equals(value, "quality"):
                plan.Uses |= Inputs.Quality;
                return (item, _) => item.CraftingQualities.Count != 0;
            case "role" when Names.Equals(value, "tool") || Names.Equals(value, "material"):
                plan.Uses |= Inputs.Role;
                CraftingRole role = Names.Equals(value, "tool") ? CraftingRole.Tool : CraftingRole.Material;
                return (item, _) => (item.CraftingRoles.GetValueOrDefault() & role) != 0;
            case "tag":
                plan.Uses |= Inputs.Tag;
                return (item, _) => item.Tags.Contains(value, Names);
            case "field":
                int split = value.IndexOf(':');
                if (split <= 0 || !Enum.TryParse<RuleMatchField>(value.Substring(0, split), true, out var field)
                    || field == RuleMatchField.CustomTag || !Names.Equals(field.ToString(), value.Substring(0, split)))
                    throw Invalid("unknown match field");
                plan.Uses |= InputFor(field);
                var filter = new RuleGroup(reference, new Dictionary<RuleMatchField, IReadOnlyList<string>> {
                    [field] = new[] { value.Substring(split + 1) } });
                return (item, _) => filter.MatchesFields(item, NeverTag);
            case "custom":
                if (!tags.TryGetValue(value, out var target)) throw Invalid("custom tag not found", "tag.unknownTag");
                if (target.Tag?.Distance != null) throw Invalid("visual tags cannot be used as membership conditions", "tag.visualReference");
                plan.Dependencies.Add(target);
                return (item, defer) => Resolve(target, item, defer);
            case "rule":
            case "rulegroup":
                string ruleName = value;
                string? groupName = null;
                if (kind == "rulegroup")
                {
                    int slash = value.IndexOf('/');
                    if (slash <= 0 || slash == value.Length - 1 || slash != value.LastIndexOf('/'))
                        throw Invalid("expected rule/group");
                    ruleName = value.Substring(0, slash);
                    groupName = value.Substring(slash + 1);
                }
                var candidates = rules[ruleName].ToArray();
                if (candidates.Length == 0) throw Invalid("named rule not found", "tag.unknownRule");
                if (candidates.Length > 1) throw Invalid("ambiguous rule name", "tag.ambiguousRule");
                if (candidates[0].Kind != RuleKind.Group) throw Invalid("referenced rule must be a Group rule", "tag.notGroup");
                var targets = candidates[0].Groups.Where(g => groupName == null || Names.Equals(g.Name, groupName))
                    .Select(g => groups[g]).ToArray();
                if (targets.Length == 0) throw Invalid("named group not found", "tag.unknownGroup");
                if (groupName != null && targets.Length > 1) throw Invalid("ambiguous group name", "tag.ambiguousGroup");
                plan.Dependencies.AddRange(targets);
                return (item, defer) => {
                    foreach (var candidate in targets) if (Resolve(candidate, item, defer)) return true;
                    return false;
                };
            default: throw Invalid("unknown predicate");
        }
    }

    private static bool NeverTag(ItemInfo item, string name) => false;

    // Validate every edge, including unexecuted branches, without using the native stack.
    private static void ValidateGraph(IEnumerable<Plan> roots)
    {
        var done = new HashSet<Plan>();
        var active = new HashSet<Plan>();
        var path = new List<(Plan Plan, int Next)>();
        foreach (var root in roots)
        {
            if (done.Contains(root)) continue;
            path.Add((root, 0));
            active.Add(root);
            while (path.Count != 0)
            {
                int last = path.Count - 1;
                var (plan, next) = path[last];
                if (next < plan.Dependencies.Count)
                {
                    var child = plan.Dependencies[next];
                    path[last] = (plan, next + 1);
                    if (done.Contains(child)) continue;
                    if (!active.Add(child))
                    {
                        var cycle = path.SkipWhile(p => p.Plan != child).Select(p => p.Plan.Name);
                        throw SortDiagnostic.Describe(new ArgumentException($"Membership reference cycle: {string.Join(" -> ", cycle)} -> {child.Name}."),
                            "tag.cycle", child.Tag?.Name ?? child.Name);
                    }
                    path.Add((child, 0));
                    continue;
                }
                foreach (var child in plan.Dependencies)
                {
                    plan.Uses |= child.Uses;
                    plan.Depth = Math.Max(plan.Depth, child.Depth + 1);
                }
                active.Remove(plan);
                done.Add(plan);
                path.RemoveAt(last);
            }
        }
    }

    private static bool Resolve(Plan plan, ItemInfo item, bool defer)
    {
        if (!defer) return Evaluate(plan, item);
        if (plan.TryGet(item, out bool found)) return found;
        throw new NeedValue(plan);
    }

    private sealed class NeedValue : Exception
    {
        internal readonly Plan Plan;
        internal NeedValue(Plan plan) => Plan = plan;
    }

    private static bool Evaluate(Plan plan, ItemInfo item)
    {
        if (plan.TryGet(item, out bool result)) return result;
        if (plan.Depth < 32) return plan.Compute(item, false);

        // A valid chain can be thousands of nodes long. Suspend on an actual cold lookup,
        // resolve it on a heap stack, then retry the side-effect-free script with that result.
        var pending = new Stack<Plan>();
        pending.Push(plan);
        while (pending.Count != 0)
        {
            var current = pending.Peek();
            try
            {
                if (!current.TryGet(item, out result)) result = current.Compute(item, true);
                pending.Pop();
            }
            catch (NeedValue need) { pending.Push(need.Plan); }
        }
        return result;
    }

    [Flags]
    private enum Inputs { Id = 0, Role = 1, Quality = 2, Tag = 4, Category = 8, Slot = 16, ModId = 32, Runtime = 64, ExactText = 128 }

    // Unknown/new fields always take the conservative instance-local path.
    private static Inputs InputFor(RuleMatchField field) => field switch {
        RuleMatchField.Id => Inputs.Id, RuleMatchField.Quality => Inputs.Quality, RuleMatchField.Tag => Inputs.Tag,
        RuleMatchField.Category => Inputs.Category, RuleMatchField.EquipmentSlot => Inputs.Slot,
        RuleMatchField.ModId => Inputs.ModId, _ => Inputs.Runtime };

    private sealed class Plan
    {
        internal readonly string Name;
        internal readonly CustomTag? Tag;
        internal Predicate? Body;
        internal readonly List<Plan> Dependencies = new();
        internal Inputs Uses;
        internal int Depth;
        private static readonly object Yes = new(), No = new();
        private readonly ConditionalWeakTable<ItemInfo, object> snapshots = new();
        private readonly ConcurrentDictionary<string, (ItemInfo Item, bool Result)> definitions = new(Names);

        internal Plan(string name, CustomTag? tag = null) { Name = name; Tag = tag; }

        private bool CanReuseId(ItemInfo item) => (Uses & Inputs.Runtime) == 0 && item.Id.Length != 0
            && ((Uses & Inputs.Role) == 0 || item.CraftingRoles.HasValue);

        // Usually game snapshots share definition data. Also handle public API projections or late
        // registry updates that supply different definition metadata for the same item identifier.
        private bool SameDefinition(ItemInfo a, ItemInfo b)
        {
            var comparer = (Uses & Inputs.ExactText) != 0 ? StringComparer.Ordinal : Names;
            return comparer.Equals(a.Id, b.Id) &&
            ((Uses & Inputs.Role) == 0 || a.CraftingRoles == b.CraftingRoles) &&
            ((Uses & Inputs.Category) == 0 || comparer.Equals(a.Category, b.Category)) &&
            ((Uses & Inputs.Slot) == 0 || comparer.Equals(a.EquipmentSlot, b.EquipmentSlot)) &&
            ((Uses & Inputs.ModId) == 0 || comparer.Equals(a.ModId, b.ModId)) &&
            ((Uses & Inputs.Quality) == 0 || ReferenceEquals(a.CraftingQualities, b.CraftingQualities) ||
                a.CraftingQualities.Keys.SequenceEqual(b.CraftingQualities.Keys, comparer)) &&
            ((Uses & Inputs.Tag) == 0 || ReferenceEquals(a.Tags, b.Tags) || a.Tags.SequenceEqual(b.Tags, comparer));
        }

        internal bool TryGet(ItemInfo item, out bool value)
        {
            value = Tag != null && Tag.Contains(item.Id);
            if (value || Body == null) return true;
            if (snapshots.TryGetValue(item, out var saved)) { value = saved == Yes; return true; }
            if (!CanReuseId(item) || !definitions.TryGetValue(item.Id, out var entry) || !SameDefinition(item, entry.Item)) return false;
            value = entry.Result;
            return true;
        }

        internal bool Compute(ItemInfo item, bool defer)
        {
            // Never execute a script, rule, or external callback inside a cache lock/value factory.
            bool value = Body!(item, defer);
            snapshots.GetValue(item, _ => value ? Yes : No);
            if (CanReuseId(item)) definitions[item.Id] = (item, value);
            return value;
        }
    }
}
