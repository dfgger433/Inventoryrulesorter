using System;
using System.Collections.Generic;

namespace InventoryRuleSorter;

/// <summary>A named item group or a visual sorting script referenced by a rule.</summary>
public sealed class CustomTag
{
    private readonly HashSet<string> members = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a snapshot of the supplied item IDs, preserving their first-occurrence order.</summary>
    /// <param name="name">The nonblank tag name. Surrounding whitespace is trimmed.</param>
    /// <param name="itemIds">Item IDs to trim and deduplicate case-insensitively. Blank IDs are skipped.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="itemIds"/> is null.</exception>
    public CustomTag(string name, IEnumerable<string> itemIds) : this(name, itemIds, condition: null) { }

    /// <summary>Creates a tag that accepts explicit IDs first, then evaluates its optional condition.</summary>
    /// <param name="name">The nonblank tag name.</param>
    /// <param name="itemIds">The explicit IDs, compared case-insensitively.</param>
    /// <param name="condition">The script evaluated for items not listed by ID, or null for a static tag.</param>
    public CustomTag(string name, IEnumerable<string> itemIds, DynamicTagCondition? condition)
        : this(name, itemIds, condition, null) { }

    internal CustomTag(string name, IEnumerable<string> itemIds, DynamicTagCondition? condition, string? reference,
        bool externalDefault = false)
    {
        Condition = condition;
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A custom tag needs a name.", nameof(name));
        if (itemIds == null) throw new ArgumentNullException(nameof(itemIds));

        Name = name.Trim();
        Reference = reference ?? BuiltInTags.LegacyPath(Name) ?? Name;
        ExternalDefault = externalDefault;
        var ids = new List<string>();
        foreach (string value in itemIds)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            string id = value.Trim();
            if (members.Add(id)) ids.Add(id);
        }
        ItemIds = ids.AsReadOnly();
    }

    internal string Reference { get; }
    internal bool ExternalDefault { get; }
    internal bool MatchesKey(string key) => StringComparer.OrdinalIgnoreCase.Equals(Reference, key) ||
        StringComparer.OrdinalIgnoreCase.Equals(Name, key) || BuiltInTags.MatchesLegacy(Reference, key) ||
        StringComparer.OrdinalIgnoreCase.Equals(Reference, BuiltInTags.LegacyPath(key));

    internal static CustomTag Visual(string name, string script, string? reference = null, bool externalDefault = false) =>
        new(name, script, reference, externalDefault);

    private CustomTag(string name, string script, string? reference, bool externalDefault)
        : this(name, Array.Empty<string>(), null, reference, externalDefault)
    {
        if (LegacyRuleSource.IsRetired(script)) throw new FormatException("A visual tag requires function score(distance).");
        Distance = SimilarityScript.Compile(script);
        VisualScript = script;
    }

    internal string? VisualScript { get; }
    internal SimilarityScript? Distance { get; }

    /// <summary>Gets the name referenced by a custom tag match or a visual rule.</summary>
    public string Name { get; }

    /// <summary>Gets the distinct item IDs, including IDs absent from the current game registry.</summary>
    public IReadOnlyList<string> ItemIds { get; }

    /// <summary>Gets the optional script that can match additional items.</summary>
    public DynamicTagCondition? Condition { get; }

    internal bool Contains(string itemId) => members.Contains(itemId);
}
