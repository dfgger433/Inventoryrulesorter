#nullable enable

using System;
using System.Collections.Generic;

namespace InventoryRuleSorter
{
    /// <summary>Identifies the metadata compared by a sorting rule.</summary>
    public enum RuleKind
    {
        /// <summary>Compares the item category.</summary>
        Category = 1,

        /// <summary>Compares the equipment slot ID.</summary>
        EquipmentSlot = 2,

        /// <summary>Compares the source mod name or ID, with base-game items placed first in either direction.</summary>
        ModName = 3,

        /// <summary>Compares the display name.</summary>
        Name = 4,

        /// <summary>Compares the game's item identifier.</summary>
        Id = 5,

        /// <summary>Compares item weight.</summary>
        Weight = 6,

        /// <summary>Compares item value.</summary>
        Value = 7,

        /// <summary>Compares item condition.</summary>
        Condition = 8,

        /// <summary>Compares the number of items in a stack or group.</summary>
        Count = 9,

        /// <summary>Compares the order provided by the item registry.</summary>
        RegistryOrder = 10,

        /// <summary>Compares the first matching group defined by the rule.</summary>
        Group = 11,

        /// <summary>Compares loaded ammunition rounds.</summary>
        AmmoRounds = 12,

        /// <summary>Compares maximum ammunition rounds.</summary>
        AmmoMaxRounds = 13,

        /// <summary>Compares current battery charge.</summary>
        BatteryCharge = 14,

        /// <summary>Compares maximum battery charge.</summary>
        BatteryMaxCharge = 15,

        /// <summary>Compares total liquid amount in a container.</summary>
        LiquidTotal = 16,

        /// <summary>Compares liquid container capacity.</summary>
        LiquidCapacity = 17,

        /// <summary>Groups containers by liquid qualities, then compares their liquid IDs.</summary>
        LiquidContents = 18
    }

    /// <summary>An immutable comparison step in a sorting profile.</summary>
    public sealed class SortRule
    {
        /// <summary>Creates a rule that compares the given metadata field.</summary>
        /// <param name="kind">The metadata to compare.</param>
        /// <param name="descending">Whether to reverse the order of items with known values.</param>
        /// <param name="orderedValues">Optional explicit priorities for text fields. Unlisted values follow listed values.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined rule kind.</exception>
        public SortRule(RuleKind kind, bool descending = false, IEnumerable<string>? orderedValues = null)
            : this(kind, descending, orderedValues, null)
        {
        }

        /// <summary>Creates a named rule that compares the given metadata field.</summary>
        /// <param name="kind">The metadata to compare.</param>
        /// <param name="descending">Whether to reverse the order of items with known values.</param>
        /// <param name="orderedValues">Optional explicit priorities for text fields.</param>
        /// <param name="displayName">The name shown in the rule editor, or null to use the built-in label.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined rule kind.</exception>
        public SortRule(RuleKind kind, bool descending, IEnumerable<string>? orderedValues, string? displayName)
            : this(kind, descending, orderedValues, displayName, null)
        {
        }

        /// <summary>Creates a rule that ranks items by the first matching group.</summary>
        /// <param name="groups">Groups in priority order, with at least one group.</param>
        /// <param name="descending">Whether to reverse the order of matched groups.</param>
        /// <param name="displayName">The optional rule label.</param>
        public SortRule(IEnumerable<RuleGroup> groups, bool descending = false, string? displayName = null)
            : this(RuleKind.Group, descending, null, displayName, groups ?? throw new ArgumentNullException(nameof(groups)))
        {
        }

        private SortRule(RuleKind kind, bool descending, IEnumerable<string>? orderedValues, string? displayName,
            IEnumerable<RuleGroup>? groups)
        {
            if (!Enum.IsDefined(typeof(RuleKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown inventory sort rule kind.");

            Kind = kind;
            Descending = descending;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
            var values = new List<string>();
            ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (orderedValues != null)
            {
                foreach (string value in orderedValues)
                {
                    if (string.IsNullOrWhiteSpace(value)) continue;
                    var key = value.Trim();
                    if (ranks.TryAdd(key, values.Count)) values.Add(key);
                }
            }
            OrderedValues = values.AsReadOnly();
            var groupList = new List<RuleGroup>(groups ?? Array.Empty<RuleGroup>());
            if (kind == RuleKind.Group && (groupList.Count == 0 || groupList.Exists(group => group is null)))
                throw new ArgumentException("A group rule requires at least one valid group.", nameof(groups));
            Groups = groupList.AsReadOnly();
        }

        private readonly Dictionary<string, int> ranks;

        /// <summary>Explicit priorities, in ascending order.</summary>
        public IReadOnlyList<string> OrderedValues { get; }

        /// <summary>Gets the match groups in priority order. Empty for field-based rules.</summary>
        public IReadOnlyList<RuleGroup> Groups { get; }

        internal SortRule WithDirection(bool descending) => new SortRule(Kind, descending, OrderedValues, DisplayName, Groups);

        internal int GroupRank(ItemInfo item, SortProfile profile)
        {
            for (int i = 0; i < Groups.Count; i++)
                if (Groups[i].Matches(item, profile)) return i;
            return int.MaxValue;
        }

        internal int Rank(string key) => ranks.TryGetValue(key, out int rank) ? rank : int.MaxValue;

        /// <summary>Gets the optional display label, independent of the comparison field.</summary>
        public string? DisplayName { get; }

        /// <summary>Gets the metadata field this rule compares.</summary>
        public RuleKind Kind { get; }

        /// <summary>Gets whether this rule reverses the order of known values.</summary>
        public bool Descending { get; }
    }

    /// <summary>An immutable sequence of rules and their custom tag definitions.</summary>
    public sealed class SortProfile
    {
        private readonly Dictionary<string, CustomTag> tagsByName = new Dictionary<string, CustomTag>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Creates a profile from a snapshot of the supplied rules.</summary>
        /// <param name="rules">Rules from highest to lowest priority. An empty sequence preserves input order.</param>
        /// <exception cref="ArgumentNullException"><paramref name="rules"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="rules"/> contains a null rule.</exception>
        public SortProfile(IEnumerable<SortRule> rules) : this(rules, Array.Empty<CustomTag>())
        {
        }

        /// <summary>Creates a profile from snapshots of its rules and named custom tags.</summary>
        /// <param name="rules">Rules from highest to lowest priority.</param>
        /// <param name="customTags">Definitions used by custom tag matches in this profile.</param>
        /// <exception cref="ArgumentNullException">Either sequence is null.</exception>
        /// <exception cref="ArgumentException">A sequence contains null, or tag names repeat ignoring case.</exception>
        public SortProfile(IEnumerable<SortRule> rules, IEnumerable<CustomTag> customTags)
        {
            if (rules is null)
                throw new ArgumentNullException(nameof(rules));
            if (customTags is null)
                throw new ArgumentNullException(nameof(customTags));

            var copy = new List<SortRule>();
            foreach (var rule in rules)
            {
                if (rule is null)
                    throw new ArgumentException("A sorting profile cannot contain a null rule.", nameof(rules));

                copy.Add(rule);
            }

            Rules = copy.AsReadOnly();

            var tags = new List<CustomTag>();
            foreach (var tag in customTags)
            {
                if (tag is null)
                    throw new ArgumentException("A sorting profile cannot contain a null tag.", nameof(customTags));
                if (!tagsByName.TryAdd(tag.Name, tag))
                    throw new ArgumentException($"Duplicate custom tag '{tag.Name}'.", nameof(customTags));
                tags.Add(tag);
            }
            CustomTags = tags.AsReadOnly();
        }

        /// <summary>Gets the custom tag definitions in their supplied order.</summary>
        public IReadOnlyList<CustomTag> CustomTags { get; }

        internal bool HasCustomTag(string itemId, string tagName) =>
            tagsByName.TryGetValue(tagName, out var tag) && tag.Contains(itemId);

        /// <summary>Gets a profile that preserves input order.</summary>
        public static SortProfile Empty { get; } = new SortProfile(Array.Empty<SortRule>());

        /// <summary>Gets the initial profile before loading any rule files.</summary>
        public static SortProfile Default => Empty;

        /// <summary>Gets the rule snapshot from highest to lowest priority.</summary>
        public IReadOnlyList<SortRule> Rules { get; }
    }
}
