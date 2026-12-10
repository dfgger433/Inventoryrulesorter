using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// <summary>Any game-provided tag on the item.</summary>
    Tag,
    /// <summary>Any crafting quality ID on the item.</summary>
    Quality,
    /// <summary>Loaded ammunition rounds.</summary>
    AmmoRounds,
    /// <summary>Maximum ammunition rounds.</summary>
    AmmoMaxRounds,
    /// <summary>Ammunition type ID.</summary>
    AmmoType,
    /// <summary>Current battery charge.</summary>
    BatteryCharge,
    /// <summary>Maximum battery charge.</summary>
    BatteryMaxCharge,
    /// <summary>Battery type ID.</summary>
    BatteryType,
    /// <summary>Any liquid ID in a liquid container.</summary>
    Liquid,
    /// <summary>Total liquid amount in a container.</summary>
    LiquidTotal,
    /// <summary>Liquid container capacity.</summary>
    LiquidCapacity,
    /// <summary>Whether a tracked item contains at least one round.</summary>
    HasAmmo,
    /// <summary>Whether a rechargeable item has a battery installed or is itself a battery.</summary>
    HasBattery,
    /// <summary>Whether a live item has any liquid content.</summary>
    HasLiquid,
    /// <summary>Any named custom tag in the supplied profile that matches this item.</summary>
    CustomTag,
}

/// <summary>Defines a named sorting group using field matches or a membership script.</summary>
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

    /// <summary>Creates a named sorting group whose membership is determined by a script.</summary>
    /// <param name="name">The nonblank group label.</param>
    /// <param name="condition">The membership script, evaluated in the owning profile.</param>
    public RuleGroup(string name, DynamicTagCondition condition)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A group needs a name.", nameof(name));
        Name = name.Trim();
        Condition = condition ?? throw new ArgumentNullException(nameof(condition));
        match = new Dictionary<RuleMatchField, IReadOnlyList<string>>();
        Match = new System.Collections.ObjectModel.ReadOnlyDictionary<RuleMatchField, IReadOnlyList<string>>(match);
    }

    /// <summary>Gets the membership script, or null for a field-based group.</summary>
    public DynamicTagCondition? Condition { get; }

    /// <summary>Gets the group label.</summary>
    public string Name { get; }

    /// <summary>Gets the fields and allowed values defining a field-based group. Empty for a script-based group.</summary>
    public IReadOnlyDictionary<RuleMatchField, IReadOnlyList<string>> Match { get; }

    private static bool TryReadNumber(ItemInfo item, RuleMatchField field, out double value)
    {
        value = field switch
        {
            RuleMatchField.AmmoRounds => item.AmmoRounds,
            RuleMatchField.AmmoMaxRounds => item.AmmoMaxRounds,
            RuleMatchField.BatteryCharge => item.BatteryCharge,
            RuleMatchField.BatteryMaxCharge => item.BatteryMaxCharge,
            RuleMatchField.LiquidTotal => item.LiquidTotal,
            RuleMatchField.LiquidCapacity => item.LiquidCapacity,
            _ => null,
        } ?? double.NaN;
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    internal bool MatchesFields(ItemInfo item, Func<ItemInfo, string, bool> hasTag)
    {
        foreach (var pair in match)
        {
            if (pair.Key == RuleMatchField.CustomTag)
            {
                bool matched = false;
                foreach (var name in pair.Value)
                    if (hasTag(item, name)) { matched = true; break; }
                if (!matched) return false;
                continue;
            }
            if (pair.Key == RuleMatchField.Tag || pair.Key == RuleMatchField.Quality || pair.Key == RuleMatchField.Liquid)
            {
                IEnumerable<string> values = pair.Key switch
                {
                    RuleMatchField.Tag => item.Tags,
                    RuleMatchField.Quality => item.CraftingQualities.Keys,
                    RuleMatchField.Liquid => item.LiquidContents.Keys,
                    _ => Array.Empty<string>(),
                };
                if (!values.Any(value => pair.Value.Contains(value, StringComparer.OrdinalIgnoreCase))) return false;
                continue;
            }

            if (pair.Key is RuleMatchField.AmmoRounds or RuleMatchField.AmmoMaxRounds or RuleMatchField.BatteryCharge or
                RuleMatchField.BatteryMaxCharge or RuleMatchField.LiquidTotal or RuleMatchField.LiquidCapacity)
            {
                if (!TryReadNumber(item, pair.Key, out double actual) || !pair.Value.Any(value => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double expected) && actual == expected)) return false;
                continue;
            }

            if (pair.Key is RuleMatchField.HasAmmo or RuleMatchField.HasBattery or RuleMatchField.HasLiquid)
            {
                bool? actual = pair.Key switch
                {
                    RuleMatchField.HasAmmo => item.AmmoRounds is int rounds ? rounds > 0 : null,
                    RuleMatchField.HasBattery => !string.IsNullOrWhiteSpace(item.BatteryType) || item.BatteryMaxCharge > 0
                        ? true : item.BatteryCharge.HasValue ? false : null,
                    RuleMatchField.HasLiquid => item.LiquidTotal is double total ? total > 0 : null,
                    _ => null,
                };
                if (!actual.HasValue || !pair.Value.Any(value => bool.TryParse(value, out bool expected) && actual == expected)) return false;
                continue;
            }

            string actualText = pair.Key switch
            {
                RuleMatchField.Id => item.Id,
                RuleMatchField.Name => item.Name,
                RuleMatchField.Category => item.Category,
                RuleMatchField.EquipmentSlot => item.EquipmentSlot,
                RuleMatchField.ModId => item.ModId,
                RuleMatchField.ModName => item.ModName,
                RuleMatchField.AmmoType => item.AmmoType,
                RuleMatchField.BatteryType => item.BatteryType,
                _ => throw new InvalidOperationException("Unknown match field."),
            };
            if (!pair.Value.Contains(actualText, StringComparer.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}
