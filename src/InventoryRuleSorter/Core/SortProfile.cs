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
        LiquidContents = 18,

        /// <summary>Clusters equal item IDs by first appearance within ties from the preceding rules.</summary>
        IdCluster = 19,

        /// <summary>Places IDs with longer shared contiguous substrings next to one another within preceding ties.</summary>
        IdSimilarity = 20,

        /// <summary>Arranges adjacent snapshots by a JavaScript metadata distance.</summary>
        VisualSimilarity = 21,

        /// <summary>Groups items by their base recipe material, then compares the amount used per item.</summary>
        MaterialRecipe = 22,

        /// <summary>Groups solid-storage containers and compares their total weight capacity.</summary>
        ContainerGroup = 23,

        /// <summary>Groups liquid containers and compares capacity, current volume and liquid IDs.</summary>
        LiquidContainerGroup = 24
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

        /// <summary>Creates a stage that minimizes the distance between neighboring items.</summary>
        /// <param name="script">A JS function body returning a nonnegative distance for a pair of snapshots.</param>
        /// <param name="descending">Whether to reverse the resulting path.</param>
        /// <param name="displayName">Optional name of the rule.</param>
        /// <returns>The compiled, immutable rule.</returns>
        public static SortRule VisualSimilarity(string script, bool descending = false, string? displayName = null) =>
            new SortRule(RuleKind.VisualSimilarity, descending, null, displayName, null, script);

        internal static SortRule FromVisualTag(string tagName, bool descending, string? displayName) =>
            new(RuleKind.VisualSimilarity, descending, null, displayName, null, visualTagName: tagName);

        internal SortRule BindVisualTag(List<CustomTag> tags)
        {
            if (VisualTagReference is not string reference) return this;
            var source = tags.Find(tag => tag.MatchesKey(reference));
            // Programmatic callers can replace a loaded tag with a name-only definition.
            if (source == null && visualTag != null)
                source = tags.Find(tag => tag.Reference == tag.Name && tag.MatchesKey(visualTag.Name));
            if (source == null)
            {
                // A standalone LoadRuleFile result must bring its definition into a new profile, too.
                source = visualTag ?? BuiltInTags.Find(reference);
                if (source != null) tags.Add(source);
            }
            if (source?.Distance == null)
                throw new ArgumentException($"VisualSimilarity '{DisplayName}' requires a visual custom tag at '{reference}'.");
            return ReferenceEquals(source, visualTag) ? this : new SortRule(Kind, Descending, null, DisplayName, null,
                visualTagName: source.Name, visualTag: source) { SourcePath = SourcePath };
        }

        private readonly CustomTag? visualTag;
        internal string? VisualTagReference => visualTag?.Reference ?? VisualTagName;
        internal string? VisualTagName { get; }

        /// <summary>Gets the resolved visual similarity script, or null for other rules.</summary>
        public string? Script { get; }
        internal SimilarityScript? Distance { get; }

        private SortRule(RuleKind kind, bool descending, IEnumerable<string>? orderedValues, string? displayName,
            IEnumerable<RuleGroup>? groups, string? script = null, string? visualTagName = null, CustomTag? visualTag = null)
        {
            if (!Enum.IsDefined(typeof(RuleKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown inventory sort rule kind.");

            if (visualTagName != null)
            {
                VisualTagName = visualTagName;
                this.visualTag = visualTag;
                Script = visualTag?.VisualScript;
                Distance = visualTag?.Distance;
            }
            else if (kind == RuleKind.VisualSimilarity)
            {
                Script = script ?? throw new ArgumentException("VisualSimilarity requires a distance script.", nameof(script));
                Distance = SimilarityScript.Compile(script);
            }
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
            if (UsesIdRanks && values.Count > 0)
                throw new ArgumentException($"{kind} determines cluster order from the input sequence.", nameof(orderedValues));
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

        internal bool UsesIdRanks => Kind is RuleKind.IdCluster or RuleKind.IdSimilarity;

        // Keep the definition's identity across editor operations, even when its label changes.
        internal string? SourcePath { get; set; }

        internal SortRule WithDirection(bool descending) => new SortRule(Kind, descending, OrderedValues, DisplayName, Groups, Script, VisualTagName, visualTag) { SourcePath = SourcePath };

        internal int GroupRank(ItemInfo item, SortProfile profile)
        {
            for (int i = 0; i < Groups.Count; i++)
                if (profile.MatchesGroup(item, Groups[i])) return i;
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
        private readonly CustomTagMatcher matcher;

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
        /// <exception cref="ArgumentException">A sequence contains null, tag names repeat ignoring case,
        /// or a script references a missing or ambiguous name, an incompatible rule, or a membership cycle.</exception>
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

            var tags = new List<CustomTag>();
            foreach (var tag in customTags)
            {
                if (tag is null)
                    throw new ArgumentException("A sorting profile cannot contain a null tag.", nameof(customTags));
                tags.Add(tag);
            }
            for (int i = 0; i < copy.Count; i++) copy[i] = copy[i].BindVisualTag(tags);
            CustomTags = tags.AsReadOnly();
            Rules = copy.AsReadOnly();
            NeedsInputOrder = copy.Exists(rule => rule.UsesIdRanks || rule.Kind == RuleKind.VisualSimilarity);
            matcher = new CustomTagMatcher(this);
        }

        /// <summary>Gets the custom tag definitions in their supplied order.</summary>
        public IReadOnlyList<CustomTag> CustomTags { get; }

        /// <summary>Checks explicit IDs and dynamic membership using this profile's session cache.</summary>
        /// <remarks>Includes the built-in tags 材料, 工具, and 装备. A supplied definition with the same name takes precedence.</remarks>
        /// <param name="item">The item snapshot to classify.</param>
        /// <param name="tagName">The case-insensitive custom tag name.</param>
        /// <returns>True if the named tag exists and matches the item.</returns>
        public bool HasCustomTag(ItemInfo item, string tagName)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            if (tagName == null) throw new ArgumentNullException(nameof(tagName));
            return matcher.Matches(item, tagName);
        }

        internal bool NeedsInputOrder { get; }

        internal bool MatchesGroup(ItemInfo item, RuleGroup group) => matcher.Matches(item, group);

        internal bool HasSourceRule(ItemInfo item)
        {
            foreach (var rule in Rules)
                foreach (var group in rule.Groups)
                    if ((group.Match.ContainsKey(RuleMatchField.ModId) || group.Match.ContainsKey(RuleMatchField.ModName)) &&
                        MatchesGroup(item, group)) return true;
            return false;
        }

        /// <summary>Gets a profile that preserves input order.</summary>
        public static SortProfile Empty { get; } = new SortProfile(Array.Empty<SortRule>());

        /// <summary>Gets the initial profile before loading any rule files.</summary>
        public static SortProfile Default => Empty;

        /// <summary>Gets the rule snapshot from highest to lowest priority.</summary>
        public IReadOnlyList<SortRule> Rules { get; }
    }
}
