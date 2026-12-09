using System;
using System.Collections.Generic;
using System.Linq;

namespace InventoryRuleSorter;

/// <summary>Identifies a text field used to match items in a custom group.</summary>
public enum RuleMatchField
{
    /// <summary>The item identifier.</summary>
    Id,
    /// <summary>The display name.</summary>
    Name,
    /// <summary>The game category.</summary>
    Category,
    /// <summary>The equipment slot identifier.</summary>
    EquipmentSlot,
    /// <summary>The stable source mod identifier.</summary>
    ModId,
    /// <summary>The display name of the source mod.</summary>
    ModName,
    /// <summary>Any tag on the item.</summary>
    Tag,
    /// <summary>Any crafting quality ID on the item.</summary>
    Quality,
}

/// <summary>Defines a named group matched by exact, case-insensitive text values.</summary>
public sealed class RuleGroup
{
    private readonly Dictionary<RuleMatchField, IReadOnlyList<string>> match;

    /// <summary>Creates a group that requires every supplied field to match one of its values.</summary>
    /// <param name="name">The group label.</param>
    /// <param name="match">The fields and accepted values.</param>
    public RuleGroup(string name, IReadOnlyDictionary<RuleMatchField, IReadOnlyList<string>> match)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A group needs a name.", nameof(name));
        if (match == null) throw new ArgumentNullException(nameof(match));
        if (match.Count == 0) throw new ArgumentException("A group needs at least one match field.", nameof(match));

        Name = name.Trim();
        this.match = new Dictionary<RuleMatchField, IReadOnlyList<string>>();
        foreach (var pair in match)
        {
            if (!Enum.IsDefined(typeof(RuleMatchField), pair.Key))
                throw new ArgumentException($"Unknown match field '{pair.Key}'.", nameof(match));
            if (pair.Value == null || pair.Value.Count == 0 || pair.Value.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException($"Match field '{pair.Key}' needs nonblank values.", nameof(match));
            this.match.Add(pair.Key, Array.AsReadOnly(pair.Value.Select(value => value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()));
        }
        Match = new System.Collections.ObjectModel.ReadOnlyDictionary<RuleMatchField, IReadOnlyList<string>>(this.match);
    }

    /// <summary>Gets the group label.</summary>
    public string Name { get; }

    /// <summary>Gets the fields and allowed values defining this group.</summary>
    public IReadOnlyDictionary<RuleMatchField, IReadOnlyList<string>> Match { get; }

    internal bool Matches(ItemInfo item)
    {
        foreach (var pair in match)
        {
            if (pair.Key == RuleMatchField.Tag || pair.Key == RuleMatchField.Quality)
            {
                IEnumerable<string> values = pair.Key == RuleMatchField.Tag
                    ? item.Tags
                    : item.CraftingQualities.Keys;
                if (!values.Any(value => pair.Value.Contains(value, StringComparer.OrdinalIgnoreCase))) return false;
                continue;
            }
            string actual = pair.Key switch
            {
                RuleMatchField.Id => item.Id,
                RuleMatchField.Name => item.Name,
                RuleMatchField.Category => item.Category,
                RuleMatchField.EquipmentSlot => item.EquipmentSlot,
                RuleMatchField.ModId => item.ModId,
                RuleMatchField.ModName => item.ModName,
                _ => throw new InvalidOperationException("Unknown match field."),
            };
            if (!pair.Value.Contains(actual, StringComparer.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}
