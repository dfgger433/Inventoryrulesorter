using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace InventoryRuleSorter;

/// <summary>A literal .NET regex shared by all evaluations of one binding.</summary>
internal sealed class RegexItemFilter
{
    internal const int MaxPatternLength = 512;
    internal const int MaxInputLength = 4096;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(25);
    private static readonly Dictionary<string, RuleMatchField> Scopes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Id"] = RuleMatchField.Id, ["Name"] = RuleMatchField.Name,
        ["Category"] = RuleMatchField.Category, ["EquipmentSlot"] = RuleMatchField.EquipmentSlot,
        ["ModId"] = RuleMatchField.ModId, ["ModName"] = RuleMatchField.ModName,
        ["Tag"] = RuleMatchField.Tag, ["Quality"] = RuleMatchField.Quality,
    };

    private readonly Regex expression;
    internal RuleMatchField? Field { get; }

    internal RegexItemFilter(string pattern, RuleMatchField? field = null)
    {
        if (string.IsNullOrEmpty(pattern)) throw new ArgumentException("Regex pattern must not be empty.");
        if (pattern.Length > MaxPatternLength)
            throw new ArgumentException($"Regex pattern exceeds {MaxPatternLength} UTF-16 characters.");
        Field = field;
        try
        {
            expression = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, MatchTimeout);
        }
        catch (ArgumentException ex)
        {
            throw new ArgumentException("Invalid regex pattern: " + ex.Message, ex);
        }
    }

    internal static RuleMatchField ParseScope(string scope) => scope != null && Scopes.TryGetValue(scope.Trim(), out var field)
        ? field : throw new ArgumentException("Regex field must be Id, Name, Category, EquipmentSlot, ModId, ModName, Tag or Quality.");

    internal static void Validate(string pattern) => _ = new RegexItemFilter(pattern);
    internal static void Validate(string pattern, string scope) => _ = new RegexItemFilter(pattern, ParseScope(scope));

    // A Text wire represents the raw lines, not item metadata. Preserve surrounding spaces until
    // the eventual textIds conversion, so anchors and whitespace in the supplied pattern work.
    internal static string FilterLines(string pattern, string text)
    {
        var filter = new RegexItemFilter(pattern);
        var matches = new List<string>();
        try
        {
            foreach (string line in Lines(text))
                if (filter.MatchesText(line)) matches.Add(line);
        }
        catch (RegexMatchTimeoutException ex)
        {
            throw new ArgumentException("Regex match timed out while filtering text lines.", ex);
        }
        return string.Join("\n", matches);
    }

    internal static IEnumerable<string> Lines(string text)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is string line)
            if (!string.IsNullOrWhiteSpace(line)) yield return line;
    }

    internal bool Matches(ItemInfo item)
    {
        try
        {
            if (Field is RuleMatchField selected) return MatchesField(item, selected);
            foreach (var field in Scopes.Values)
                if (MatchesField(item, field)) return true;
            return false;
        }
        catch (RegexMatchTimeoutException) { return false; }
    }

    private bool MatchesField(ItemInfo item, RuleMatchField field) => field switch
    {
        RuleMatchField.Id => MatchesText(item.Id), RuleMatchField.Name => MatchesText(item.Name),
        RuleMatchField.Category => MatchesText(item.Category), RuleMatchField.EquipmentSlot => MatchesText(item.EquipmentSlot),
        RuleMatchField.ModId => MatchesText(item.ModId), RuleMatchField.ModName => MatchesText(item.ModName),
        RuleMatchField.Tag => AnyMatch(item.Tags), RuleMatchField.Quality => AnyMatch(item.CraftingQualities.Keys),
        _ => throw new InvalidOperationException("Unsupported regex field."),
    };

    private bool AnyMatch(IEnumerable<string> values)
    {
        foreach (string value in values)
            if (MatchesText(value)) return true;
        return false;
    }

    // Never truncate: a partial field must not produce a false positive for end anchors.
    private bool MatchesText(string value) => value.Length > 0 && value.Length <= MaxInputLength && expression.IsMatch(value);
}
