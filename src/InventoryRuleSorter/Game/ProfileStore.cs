using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace InventoryRuleSorter;

internal static class ProfileStore
{
    private const string TagDirectory = "tags";
    private const string LegacyTagFileName = "definitions.json";
    private const string ScriptDirectory = "scripts";
    private const string DefaultTagDirectory = "default-tags";

    internal static SortProfile Load(string directory)
    {
        lock (typeof(ProfileStore))
            return Directory.Exists(directory) ? ReadRules(directory) : SortProfile.Empty;
    }

    // Default tags ship next to the rules directory. A player definition with the same name wins,
    // so upgrading the mod never overwrites a campaign's own dynamic grouping.
    internal static SortProfile LoadWithDefaults(string directory)
    {
        lock (typeof(ProfileStore))
        {
            var profile = Directory.Exists(directory) ? ReadRules(directory) : SortProfile.Empty;
            string parent = Path.GetDirectoryName(Path.GetFullPath(directory)) ?? ".";
            string defaults = Path.Combine(parent, DefaultTagDirectory);
            if (!Directory.Exists(defaults)) return profile;
            var names = new HashSet<string>(profile.CustomTags.Select(tag => tag.Name), StringComparer.OrdinalIgnoreCase);
            var extra = ReadTagDirectory(defaults, defaults).Where(tag => names.Add(tag.Name)).ToArray();
            return extra.Length == 0 ? profile : new SortProfile(profile.Rules, profile.CustomTags.Concat(extra));
        }
    }

    private static SortProfile ReadRules(string directory)
    {
        var rules = ReadRuleFiles(directory);
        var tags = ReadTags(directory);
        try
        {
            return new SortProfile(rules, tags);
        }
        catch (ArgumentException error)
        {
            string source = tags.Length == 0 ? $"'{directory}'" : $"'{directory}' (custom tags)";
            throw new InvalidDataException($"Invalid sort profile {source}: {error.Message}", error);
        }
    }

    // Candidates can reference a player's active definitions; bind only when they enter a profile.
    internal static IReadOnlyList<SortRule> ReadRuleFiles(string directory) => Directory.Exists(directory)
        ? Directory.EnumerateFiles(directory, "*.json").OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).Select(ReadRule).ToArray()
        : Array.Empty<SortRule>();

    private static JObject ReadObject(string path)
    {
        using var stream = File.OpenText(path);
        using var reader = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None };
        var document = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        while (reader.Read())
            if (reader.TokenType != JsonToken.Comment) throw new InvalidDataException("Unexpected content after the JSON object.");
        return document;
    }

    private static CustomTag[] ReadTags(string directory) =>
        ReadTagDirectory(Path.Combine(directory, TagDirectory), directory);

    private static CustomTag[] ReadTagDirectory(string tagDirectory, string scriptRoot)
    {
        if (!Directory.Exists(tagDirectory)) return Array.Empty<CustomTag>();
        var tags = new List<CustomTag>();
        string legacy = Path.Combine(tagDirectory, LegacyTagFileName);
        if (File.Exists(legacy))
        {
            try
            {
                foreach (var property in ReadObject(legacy).Properties())
                    tags.Add(ParseTag(property.Name, property.Value, scriptRoot, legacy));
            }
            catch (Exception error) when (error is JsonException || error is InvalidDataException || error is ArgumentException)
            {
                throw new InvalidDataException($"Invalid custom tag definitions '{legacy}': {error.Message}", error);
            }
        }
        foreach (string path in Directory.EnumerateFiles(tagDirectory, "*.json").OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            if (string.Equals(Path.GetFileName(path), LegacyTagFileName, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                tags.Add(ReadTagFile(path, scriptRoot));
            }
            catch (Exception error) when (error is JsonException || error is InvalidDataException || error is ArgumentException)
            {
                throw new InvalidDataException($"Invalid custom tag '{path}': {error.Message}", error);
            }
        }
        return tags.ToArray();
    }

    // A per-tag file is either { "name": ..., "itemIds": [...], "scriptFile": ... } or the
    // legacy single-entry object { "工具": [...] }. The tag name is never inferred from a stem
    // that was sanitized for the filesystem.
    private static CustomTag ReadTagFile(string path, string scriptRoot)
    {
        var document = ReadObject(path);
        if (document.Property("name") is JProperty nameProperty)
        {
            if (nameProperty.Value is not JValue { Value: string name } || string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException("A custom tag file requires a nonblank name string.");
            return ParseTagDefinition(name, document, scriptRoot, path);
        }
        if (document.Count == 1)
        {
            var entry = document.Properties().First();
            if (string.IsNullOrWhiteSpace(entry.Name))
                throw new InvalidDataException("A custom tag entry needs a nonblank name.");
            return ParseTag(entry.Name, entry.Value, scriptRoot, path);
        }
        throw new InvalidDataException("A custom tag file needs a name and definition, or exactly one tag entry.");
    }

    private static CustomTag ParseTag(string name, JToken value, string scriptRoot, string source)
    {
        if (value is JArray staticIds) return new CustomTag(name, ParseItemIds(name, staticIds));
        if (value is not JObject definition)
            throw new InvalidDataException($"Custom tag '{name}' must be an item ID array or a definition object.");
        return ParseTagDefinition(name, definition, scriptRoot, source);
    }

    private static CustomTag ParseTagDefinition(string name, JObject definition, string scriptRoot, string source)
    {
        foreach (var field in definition.Properties())
            if (field.Name is not ("name" or "itemIds" or "script" or "scriptFile"))
                throw new InvalidDataException($"Unknown field '{field.Name}' in custom tag '{name}'.");
        var itemIds = definition["itemIds"] is JToken ids ? ParseItemIds(name, ids) : Array.Empty<string>();
        return new CustomTag(name, itemIds, ParseCondition(definition, $"Custom tag '{name}'", scriptRoot));
    }

    private static DynamicTagCondition? ParseCondition(JObject definition, string owner, string directory)
    {
        var inline = definition.Property("script");
        var file = definition.Property("scriptFile");
        if (inline != null && file != null)
            throw new InvalidDataException($"{owner} cannot use both script and scriptFile.");
        if (inline != null) return ParseScript(inline.Value, owner);
        if (file != null) return ParseScriptFile(file.Value, owner, directory);
        return null;
    }

    private static DynamicTagCondition ParseScript(JToken? token, string owner)
    {
        if (token is not JValue { Value: string script } || string.IsNullOrWhiteSpace(script))
            throw new InvalidDataException($"{owner} requires a nonblank script string.");
        return Compile(script, owner);
    }

    // Script paths are relative to the rule directory (the directory containing the rule JSON),
    // and may only point inside it. A player can move a script next to its rule, while a
    // malformed file cannot escape the rule pack.
    private static DynamicTagCondition ParseScriptFile(JToken? token, string owner, string directory)
    {
        if (token is not JValue { Value: string relative } || string.IsNullOrWhiteSpace(relative))
            throw new InvalidDataException($"{owner} requires a nonblank scriptFile path.");
        string root = Path.GetFullPath(directory);
        string full;
        try { full = Path.GetFullPath(Path.Combine(root, relative)); }
        catch (Exception error) when (error is ArgumentException || error is NotSupportedException || error is PathTooLongException)
        {
            throw new InvalidDataException($"{owner}: invalid scriptFile path '{relative}'.", error);
        }
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
            !full.Equals(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{owner}: scriptFile '{relative}' leaves the rule directory.");
        if (!File.Exists(full))
            throw new InvalidDataException($"{owner}: script file '{relative}' was not found.");
        string script = File.ReadAllText(full).TrimEnd('\r', '\n');
        if (string.IsNullOrWhiteSpace(script))
            throw new InvalidDataException($"{owner}: script file '{relative}' is empty.");
        return Compile(script, owner);
    }

    private static DynamicTagCondition Compile(string script, string owner)
    {
        try
        {
            return new DynamicTagCondition(script);
        }
        catch (Exception error) when (error is ArgumentException || error is FormatException)
        {
            throw new InvalidDataException($"{owner}: {error.Message}", error);
        }
    }

    private static IEnumerable<string> ParseItemIds(string name, JToken value)
    {
        if (value is not JArray ids || ids.Any(id => id.Type != JTokenType.String))
            throw new InvalidDataException($"Custom tag '{name}' requires an array of item ID strings.");
        return ids.Values<string>().Select(id => id!);
    }

    // One tag per file keeps hand editing independent and lets a rule pack add or remove a tag
    // without rewriting every other definition.
    private static string TagFileName(string name, HashSet<string> used)
    {
        var builder = new StringBuilder();
        foreach (char character in name.Trim())
            builder.Append(Path.GetInvalidFileNameChars().Contains(character) || character is '/' or '\\' ? '_' : character);
        string stem = builder.ToString().Trim().TrimEnd('.');
        if (stem.Length == 0) stem = "tag";
        if (stem.Length > 80) stem = stem.Substring(0, 80);
        if (string.Equals(stem, Path.GetFileNameWithoutExtension(LegacyTagFileName), StringComparison.OrdinalIgnoreCase) ||
            IsReservedFileName(stem))
            stem = "tag-" + stem;
        string candidate = stem;
        int suffix = 2;
        while (!used.Add(candidate))
            candidate = stem + "-" + suffix++.ToString(CultureInfo.InvariantCulture);
        return candidate + ".json";
    }

    private static bool IsReservedFileName(string stem)
    {
        if (stem.Equals("CON", StringComparison.OrdinalIgnoreCase) || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase))
            return true;
        if (stem.Length != 4) return false;
        string prefix = stem.Substring(0, 3).ToUpperInvariant();
        return (prefix == "COM" || prefix == "LPT") && char.IsDigit(stem[3]) && stem[3] != '0';
    }

    private static JObject SerializeTag(CustomTag tag, string? scriptFile)
    {
        var document = new JObject { ["name"] = tag.Name };
        if (tag.ItemIds.Count > 0) document["itemIds"] = new JArray(tag.ItemIds);
        if (tag.Condition != null) document["scriptFile"] = scriptFile;
        return document;
    }

    internal static SortRule ReadRule(string path)
    {
        string full = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(full) ?? ".";
        try
        {
            var document = ReadObject(full).ToObject<RuleDocument>(JsonSerializer.Create(new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                TypeNameHandling = TypeNameHandling.None,
            }));
            return ParseRule(document, Path.GetFileNameWithoutExtension(full), directory);
        }
        catch (Exception error) when (error is JsonException || error is InvalidDataException)
        {
            throw new InvalidDataException($"Invalid sort rule '{path}': {error.Message}", error);
        }
    }

    private static SortRule ParseRule(RuleDocument? rule, string? fallbackName, string directory)
    {
        if (rule?.Kind == null || !Enum.TryParse(rule.Kind, true, out RuleKind kind) ||
            !string.Equals(kind.ToString(), rule.Kind, StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(typeof(RuleKind), kind))
            throw new InvalidDataException($"Unknown sort rule '{rule?.Kind}'.");
        string? name = string.IsNullOrWhiteSpace(rule.Name) ? fallbackName : rule.Name;
        if (kind == RuleKind.Group)
        {
            if (rule.OrderedValues is { Length: > 0 }) throw new InvalidDataException("Use groups for a Group rule.");
            if (rule.Groups is not JArray { Count: > 0 } groups) throw new InvalidDataException("A Group rule requires a nonempty groups array.");
            return new SortRule(groups.Select(group => ParseGroup(group, directory)), rule.Descending, name);
        }
        if (rule.Groups != null) throw new InvalidDataException("The groups field requires kind Group.");
        if (rule.OrderedValues is { Length: > 0 } && kind is RuleKind.IdCluster or RuleKind.Weight or RuleKind.Value or RuleKind.Condition or RuleKind.Count or RuleKind.RegistryOrder or
            RuleKind.AmmoRounds or RuleKind.AmmoMaxRounds or RuleKind.BatteryCharge or RuleKind.BatteryMaxCharge or RuleKind.LiquidTotal or RuleKind.LiquidCapacity or RuleKind.LiquidContents)
            throw new InvalidDataException($"Rule '{kind}' does not accept orderedValues.");
        return new SortRule(kind, rule.Descending, rule.OrderedValues, name);
    }

    private static RuleGroup ParseGroup(JToken token, string directory)
    {
        if (token is not JObject group || group["name"] is not JValue { Value: string name } || string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException("Each group needs a nonblank name.");
        int scripts = (group.Property("script") != null ? 1 : 0) + (group.Property("scriptFile") != null ? 1 : 0);
        int matches = group.Property("match") != null ? 1 : 0;
        if (group.Count != 2 || scripts + matches != 1)
            throw new InvalidDataException($"Group '{name}' requires exactly one of match, script or scriptFile, and no other fields.");
        if (scripts == 1) return new RuleGroup(name, ParseCondition(group, $"Group '{name}'", directory)!);
        if (group["match"] is not JObject { Count: > 0 } criteria)
            throw new InvalidDataException($"Group '{name}' requires a nonempty match object.");

        var match = new Dictionary<RuleMatchField, IReadOnlyList<string>>();
        foreach (var property in criteria.Properties())
        {
            if (!Enum.TryParse(property.Name, true, out RuleMatchField field) ||
                !string.Equals(field.ToString(), property.Name, StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(typeof(RuleMatchField), field))
                throw new InvalidDataException($"Unknown group match field '{property.Name}'.");
            if (property.Value is not JArray { Count: > 0 } values ||
                values.Any(value => value.Type != JTokenType.String || string.IsNullOrWhiteSpace((string?)value)))
                throw new InvalidDataException($"Match field '{property.Name}' requires a nonempty array of nonblank strings.");
            if (!match.TryAdd(field, values.Values<string>().Select(value => value!).ToArray()))
                throw new InvalidDataException($"Duplicate group match field '{property.Name}'.");
        }
        return new RuleGroup(name, match);
    }

    private static JObject SerializeGroup(RuleGroup group, string? scriptFile)
    {
        var document = new JObject { ["name"] = group.Name };
        if (group.Condition != null)
            document["scriptFile"] = scriptFile;
        else
            document["match"] = new JObject(group.Match.Select(pair => new JProperty(pair.Key.ToString(), new JArray(pair.Value))));
        return document;
    }

    internal static void Save(string directory, SortProfile profile)
    {
        lock (typeof(ProfileStore))
        {
            string backup = directory + ".bak";
            string staging = directory + ".tmp-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(staging);
            try
            {
                string scriptDirectory = Path.Combine(staging, ScriptDirectory);
                int digits = Math.Max(4, profile.Rules.Count.ToString(CultureInfo.InvariantCulture).Length);
                for (int i = 0; i < profile.Rules.Count; i++)
                {
                    var rule = profile.Rules[i];
                    string position = (i + 1).ToString("D" + digits, CultureInfo.InvariantCulture);
                    var groups = new JArray();
                    for (int g = 0; g < rule.Groups.Count; g++)
                    {
                        var group = rule.Groups[g];
                        groups.Add(SerializeGroup(group, group.Condition == null ? null : WriteScript(scriptDirectory, $"{position}-{g + 1}.js", group.Condition.Script)));
                    }
                    var document = new RuleDocument
                    {
                        Name = rule.DisplayName ?? rule.Kind.ToString(),
                        Kind = rule.Kind.ToString(),
                        Descending = rule.Descending,
                        OrderedValues = rule.OrderedValues.Count > 0 ? rule.OrderedValues.ToArray() : null,
                        Groups = groups.Count == 0 ? null : groups,
                    };
                    File.WriteAllText(Path.Combine(staging, $"{position}.json"), JsonConvert.SerializeObject(document, Formatting.Indented) + Environment.NewLine);
                }

                if (profile.CustomTags.Count > 0)
                {
                    string tagDirectory = Path.Combine(staging, TagDirectory);
                    Directory.CreateDirectory(tagDirectory);
                    var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < profile.CustomTags.Count; i++)
                    {
                        var tag = profile.CustomTags[i];
                        string? scriptFile = tag.Condition == null ? null
                            : WriteScript(scriptDirectory, $"tag-{i + 1:D4}.js", tag.Condition.Script);
                        string name = TagFileName(tag.Name, usedNames);
                        File.WriteAllText(Path.Combine(tagDirectory, name), SerializeTag(tag, scriptFile).ToString(Formatting.Indented) + Environment.NewLine);
                    }
                }

                if (Directory.Exists(directory))
                {
                    try
                    {
                        // Keep the previous set intact until all new files have been written.
                        if (Directory.Exists(backup)) Directory.Delete(backup, recursive: true);
                        Directory.Move(directory, backup);
                        Directory.Move(staging, directory);
                    }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                    {
                        // A file browser or indexer can hold the directory itself open, which
                        // blocks a rename while still allowing files inside it to be replaced.
                        if (!Directory.Exists(directory) && Directory.Exists(backup))
                        {
                            try { Directory.Move(backup, directory); }
                            catch (Exception restore) when (restore is IOException || restore is UnauthorizedAccessException) { }
                        }
                        SaveInPlace(directory, staging);
                    }
                }
                else Directory.Move(staging, directory);
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            }
        }
    }

    // Scripts live beside the rules so one rule can be edited without rewriting any other file.
    private static string WriteScript(string directory, string name, string script)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, name), script);
        return ScriptDirectory + "/" + name;
    }

    // Fallback for a directory rename blocked by a browser or indexer: replace the known files
    // in place and remove files that belonged only to the previous profile.
    private static void SaveInPlace(string directory, string staging)
    {
        Directory.CreateDirectory(directory);
        foreach (string source in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(staging, source);
            string target = Path.Combine(directory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
        RemoveStaleFiles(staging, directory, ".", "*.json");
        RemoveStaleFiles(staging, directory, TagDirectory, "*.json");
        RemoveStaleFiles(staging, directory, ScriptDirectory, "*.js");
    }

    private static void RemoveStaleFiles(string staging, string directory, string subdirectory, string pattern)
    {
        string source = Path.Combine(staging, subdirectory);
        string target = Path.Combine(directory, subdirectory);
        if (!Directory.Exists(target)) return;
        var keep = new HashSet<string>(Directory.Exists(source)
            ? Directory.EnumerateFiles(source, pattern).Select(file => Path.GetFileName(file)!)
            : Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(target, pattern))
            if (!keep.Contains(Path.GetFileName(file))) File.Delete(file);
        if (subdirectory != "." && !Directory.EnumerateFileSystemEntries(target).Any())
            Directory.Delete(target);
    }

    private sealed class RuleDocument
    {
        [JsonProperty("name")]
        public string? Name { get; set; }
        [JsonProperty("kind")]
        public string? Kind { get; set; }
        [JsonProperty("descending")]
        public bool Descending { get; set; }
        [JsonProperty("orderedValues", NullValueHandling = NullValueHandling.Ignore)]
        public string[]? OrderedValues { get; set; }
        [JsonProperty("groups", NullValueHandling = NullValueHandling.Ignore)]
        public JToken? Groups { get; set; }
    }
}
