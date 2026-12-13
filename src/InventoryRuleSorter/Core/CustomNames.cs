using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace InventoryRuleSorter;

// Name catalogs are player data, separate from both the shipped locales and the
// active rules directory that ProfileStore replaces as a unit on save.
internal static class CustomNames
{
    private const string FileName = "custom-names.json";
    internal const string Default = "default";

    internal static bool IsCatalog(string path) =>
        string.Equals(Path.GetFileName(path), FileName, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "rule-candidates", StringComparison.OrdinalIgnoreCase);

    internal static string RuleKey(SortRule rule) => "rule.custom." + rule.Kind + "." + rule.DisplayName;
    internal static string TagKey(CustomTag tag) => "tag.custom." + tag.Name;

    internal static void Load(string root, Action<string, string, string> add, Action<string>? warn)
    {
        Visit(root, "rule.custom.", null, add, warn);
        Visit(root, "tag.custom.", null, add, warn);
    }

    internal static void Register(string root, SortProfile profile, IEnumerable<SortRule> candidates, Action<string>? warn)
    {
        var rules = profile.Rules.Concat(candidates).Where(rule => !SorterText.IsPreset(rule));
        var tags = profile.CustomTags.Where(tag => !SorterText.IsPreset(tag));
        Visit(root, "rule.custom.", rules.Select(rule => (RuleKey(rule), rule.DisplayName!)), null, warn);
        Visit(root, "tag.custom.", tags.Select(tag => (TagKey(tag), tag.Name)), null, warn);
    }

    private static void Visit(string root, string prefix, IEnumerable<(string Key, string Name)>? names,
        Action<string, string, string>? add, Action<string>? warn)
    {
        string directory = Path.Combine(root, "rule-candidates");
        if (prefix == "tag.custom.") directory = Path.Combine(directory, "scripts");
        string path = Path.Combine(directory, FileName);
        try
        {
            bool exists = File.Exists(path);
            var document = exists ? ProfileStore.ReadObject(path) : new JObject();
            if (add != null)
            {
                foreach (var language in document.Properties())
                {
                    if (language.Value is not JObject entries) { warn?.Invoke($"Invalid language '{language.Name}' in '{path}'."); continue; }
                    foreach (var entry in entries.Properties())
                        if (entry.Name.StartsWith(prefix, StringComparison.Ordinal) && entry.Value is JValue { Value: string label } && !string.IsNullOrWhiteSpace(label))
                            add(SorterText.Normalize(language.Name), entry.Name, label);
                        else warn?.Invoke($"Invalid custom name '{entry.Name}' in '{path}'.");
                }
                return;
            }

            // Append missing defaults only. Never remove translations for disabled candidates.
            if (document[Default] == null) document[Default] = new JObject();
            if (document[Default] is not JObject defaults) throw new InvalidDataException("Expected a default name object.");
            bool changed = !exists;
            foreach (var (key, name) in names!)
                if (defaults.Property(key) == null) { defaults[key] = name; changed = true; }
            if (!changed) return;
            Directory.CreateDirectory(directory);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, document.ToString(Formatting.Indented) + Environment.NewLine);
                if (exists) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            warn?.Invoke($"Could not process custom names '{path}': {ex.Message}");
        }
    }
}
