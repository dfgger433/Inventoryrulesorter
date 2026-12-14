using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryRuleSorter;

// Only expose rules the tag picker can round-trip without discarding conditions.
internal static class TagRuleDraft
{
    internal static bool CanEdit(SortRule rule) => rule.VisualTagName != null ||
        (rule.Kind == RuleKind.Group && rule.Groups.All(group => group.Match.Count == 1 &&
            group.Match.TryGetValue(RuleMatchField.CustomTag, out var values) && values.Count == 1));

    internal static string Key(RuleGroup group) => group.Match[RuleMatchField.CustomTag][0];

    internal static RuleGroup Group(string key, IReadOnlyList<RuleGroup> groups, string? label = null)
    {
        string name = label ?? key;
        for (int suffix = 1; groups.Any(g => StringComparer.OrdinalIgnoreCase.Equals(g.Name, name)); suffix++)
            name = "CustomTag:" + (label ?? key) + (suffix == 1 ? string.Empty : "#" + suffix);
        return new RuleGroup(name, new Dictionary<RuleMatchField, IReadOnlyList<string>> { [RuleMatchField.CustomTag] = new[] { key } });
    }

    internal static SortRule Build(IReadOnlyList<RuleGroup> groups, IReadOnlyList<CustomTag> tags, bool descending, string name)
    {
        if (groups.Count == 1 && tags.FirstOrDefault(tag => tag.Distance != null && tag.MatchesKey(Key(groups[0]))) is { } visual)
            return SortRule.FromVisualTag(visual.Reference, descending, name);
        return new SortRule(groups, descending, name);
    }
}
