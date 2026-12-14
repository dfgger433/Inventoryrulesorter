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
    private const string DefaultTagDirectory = "defaults";
    private const string EnabledFile = "enabled.json";

    internal static SortProfile Load(string directory)
    {
        lock (typeof(ProfileStore))
            return Directory.Exists(directory) ? ReadRules(directory) : SortProfile.Empty;
    }

    // The game also offers the embedded presets when the rule library is missing.
    internal static SortProfile LoadWithDefaults(string directory)
    {
        lock (typeof(ProfileStore))
            return ReadRules(directory, includeDefaults: true);
    }

    private static SortProfile ReadRules(string directory, bool includeDefaults = false)
    {
        var rules = ReadEnabledRules(directory);
        var tags = ReadProfileTags(directory, includeDefaults);
        try
        {
            return new SortProfile(rules, tags);
        }
        catch (ArgumentException error)
        {
            string source = tags.Count == 0 ? $"'{directory}'" : $"'{directory}' (custom tags)";
            throw new InvalidDataException($"Invalid sort profile {source}: {error.Message}", error);
        }
    }

    private static List<CustomTag> ReadProfileTags(string directory, bool includeDefaults = false)
    {
        string tagDirectory = Path.Combine(directory, TagDirectory);
        string defaults = Path.Combine(tagDirectory, DefaultTagDirectory);
        var player = ReadTagDirectory(tagDirectory, directory);
        var tags = player.Select(entry => entry.Tag).ToList();
        // A copied library and rules.bak each own their defaults and their scripts.
        if (includeDefaults || Directory.Exists(defaults))
        {
            var shipped = ReadTagDirectory(defaults, directory, isDefault: true)
                .Where(entry => !entry.RetiredEmpty || BuiltInTags.Find(entry.Tag.Name) == null)
                .ToArray();
            var replacements = shipped.Where(entry => !entry.RetiredEmpty).Select(entry => entry.Tag)
                .Concat(BuiltInTags.Definitions).ToLookup(tag => tag.Name, StringComparer.OrdinalIgnoreCase);
            // Previous saves copied defaults into the player directory. Revive an empty retired
            // copy when its replacement ships, preserving the slot and all intentional overrides.
            for (int i = 0; i < player.Length; i++)
                if (player[i].RetiredEmpty) tags[i] = replacements[tags[i].Name].FirstOrDefault() ?? tags[i];
            var keys = new HashSet<string>(tags.Select(tag => tag.Reference), StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(tags.Select(tag => tag.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var tag in shipped.Select(entry => entry.Tag).Concat(BuiltInTags.Definitions))
            {
                if (keys.Contains(tag.Reference) || (BuiltInTags.Find(tag.Reference) == null && names.Contains(tag.Name))) continue;
                keys.Add(tag.Reference);
                names.Add(tag.Name);
                tags.Add(tag);
            }
        }
        return tags;
    }

    private static bool IsDefinition(string path) => !CustomNames.IsCatalog(path) &&
        !string.Equals(Path.GetFileName(path), EnabledFile, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<SortRule> ReadEnabledRules(string directory)
    {
        string path = Path.Combine(directory, EnabledFile);
        if (!File.Exists(path)) return ReadRuleFiles(directory);
        JObject document;
        try { document = ReadObject(path); }
        catch (JsonException error) { throw new InvalidDataException($"Invalid rule list '{path}': {error.Message}", error); }
        if (document.Count != 1 || document["enabled"] is not JArray entries)
            throw new InvalidDataException($"'{path}' requires an enabled array of rule filenames.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<SortRule>();
        foreach (var entry in entries)
        {
            if (entry is not JValue { Value: string name } || name.Length <= 5 ||
                !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !IsDefinition(name) ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || !seen.Add(name))
                throw new InvalidDataException($"Invalid or duplicate rule filename '{entry}' in '{path}'.");
            string rulePath = Path.Combine(directory, name);
            if (!File.Exists(rulePath)) throw new InvalidDataException($"Missing rule '{name}' in '{path}'.");
            if (ReadActiveRule(rulePath, legacyOrder: false).Rule is { } rule) result.Add(rule);
        }
        return result;
    }

    // The editor lists the entire library. A broken inactive rule must not hide other choices.
    internal static IReadOnlyList<SortRule> ReadRuleFiles(string directory, Action<string>? warn = null)
    {
        if (!Directory.Exists(directory)) return Array.Empty<SortRule>();
        bool legacy = !File.Exists(Path.Combine(directory, EnabledFile));
        var files = new List<(SortRule Rule, int? Order)>();
        foreach (string path in Directory.EnumerateFiles(directory, "*.json").Where(IsDefinition))
        {
            try
            {
                var (rule, order) = ReadActiveRule(path, legacy);
                if (rule != null) files.Add((rule, order));
            }
            catch (Exception ex) when (warn != null && ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                warn(ex.Message);
            }
        }
        return files.OrderBy(file => !file.Order.HasValue).ThenBy(file => file.Order)
            .ThenBy(file => file.Rule.SourcePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(file => file.Rule.SourcePath, StringComparer.Ordinal)
            .Select(file => file.Rule).ToArray();
    }

    internal static JObject ReadObject(string path)
    {
        using var stream = File.OpenText(path);
        using var reader = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None };
        var document = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        while (reader.Read())
            if (reader.TokenType != JsonToken.Comment) throw new InvalidDataException("Unexpected content after the JSON object.");
        return document;
    }

    private static (CustomTag Tag, bool RetiredEmpty)[] ReadTagDirectory(string tagDirectory, string scriptRoot, bool isDefault = false)
    {
        if (!Directory.Exists(tagDirectory)) return Array.Empty<(CustomTag, bool)>();
        var tags = new List<(CustomTag, bool)>();
        string legacy = Path.Combine(tagDirectory, LegacyTagFileName);
        if (File.Exists(legacy))
        {
            try
            {
                foreach (var property in ReadObject(legacy).Properties())
                    tags.Add(ParseTag(property.Name, property.Value, scriptRoot, isDefault));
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
                tags.Add(ReadTagFile(path, scriptRoot, isDefault));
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
    private static (CustomTag, bool) ReadTagFile(string path, string scriptRoot, bool isDefault)
    {
        var document = ReadObject(path);
        if (document.Property("name") is JProperty nameProperty)
        {
            if (nameProperty.Value is not JValue { Value: string name } || string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException("A custom tag file requires a nonblank name string.");
            string? reference = null;
            if (isDefault &&
                document["scriptFile"] is JValue { Value: string file } &&
                (file.StartsWith(BuiltInTags.ScriptPrefix, StringComparison.Ordinal) || file.StartsWith(BuiltInTags.CandidatePrefix, StringComparison.Ordinal) ||
                 file.StartsWith(BuiltInTags.LegacyPrefix, StringComparison.Ordinal)))
            {
                reference = BuiltInTags.LegacyPath(file) ?? file;
                document["scriptFile"] = reference;
            }
            else if (!isDefault)
            {
                reference = BuiltInTags.LegacyPath(name.Trim()) ?? "./rules/tags/" + Path.GetFileName(path);
                if (document.Property("overrides") is JProperty origin)
                {
                    if (origin.Value is not JValue { Value: string key } || BuiltInTags.Find(key) is not { } original ||
                        (key != original.Reference && !key.StartsWith(BuiltInTags.LegacyPrefix, StringComparison.Ordinal) &&
                         !key.StartsWith(BuiltInTags.CandidatePrefix, StringComparison.Ordinal)))
                        throw new InvalidDataException($"Unknown built-in tag path '{origin.Value}'.");
                    reference = original.Reference;
                    origin.Remove();
                }
            }
            if (reference != null && BuiltInTags.MatchesLegacy(reference, name.Trim()))
                name = BuiltInTags.Find(reference)!.Name;
            return ParseTagDefinition(name, document, scriptRoot, reference, isDefault);
        }
        if (document.Count == 1)
        {
            var entry = document.Properties().First();
            if (string.IsNullOrWhiteSpace(entry.Name))
                throw new InvalidDataException("A custom tag entry needs a nonblank name.");
            return ParseTag(entry.Name, entry.Value, scriptRoot, isDefault);
        }
        throw new InvalidDataException("A custom tag file needs a name and definition, or exactly one tag entry.");
    }

    private static (CustomTag, bool) ParseTag(string name, JToken value, string scriptRoot, bool isDefault)
    {
        if (value is JArray staticIds) return (new CustomTag(name, ParseItemIds(name, staticIds), null, null, isDefault), false);
        if (value is not JObject definition)
            throw new InvalidDataException($"Custom tag '{name}' must be an item ID array or a definition object.");
        return ParseTagDefinition(name, definition, scriptRoot, externalDefault: isDefault);
    }

    private static (CustomTag, bool) ParseTagDefinition(string name, JObject definition, string scriptRoot,
        string? reference = null, bool externalDefault = false)
    {
        foreach (var field in definition.Properties())
            if (field.Name is not ("name" or "kind" or "itemIds" or "script" or "scriptFile"))
                throw new InvalidDataException($"Unknown field '{field.Name}' in custom tag '{name}'.");
        if (definition["kind"] is JToken kind)
        {
            if (kind is not JValue { Value: "VisualSimilarity" } || definition.Property("itemIds") != null)
                throw new InvalidDataException($"Custom tag '{name}' supports only kind VisualSimilarity without itemIds.");
            string source = ReadScript(definition, $"Visual tag '{name}'", scriptRoot)
                ?? throw new InvalidDataException($"Visual tag '{name}' needs script or scriptFile.");
            var builtIn = BuiltInTags.Find(reference ?? name);
            if (builtIn?.VisualScript == source && (builtIn.Name == name ||
                (builtIn.Reference == BuiltInTags.VisualPath && name == BuiltInTags.LegacyVisual)))
                return (builtIn, false);
            try { return (CustomTag.Visual(name, source, reference, externalDefault), false); }
            catch (FormatException ex) { throw new InvalidDataException($"Visual tag '{name}': {ex.Message}", ex); }
        }
        var itemIds = definition["itemIds"] is JToken ids ? ParseItemIds(name, ids) : Array.Empty<string>();
        var condition = ParseCondition(definition, $"Custom tag '{name}'", scriptRoot);
        var tag = new CustomTag(name, itemIds, condition, reference, externalDefault);
        if (condition != null && tag.ItemIds.Count == 0 && BuiltInTags.Find(tag.Reference) is { } original &&
            (original.Name == name || (original.Reference == BuiltInTags.VisualPath &&
                name == BuiltInTags.LegacyVisual)) && original.Condition?.Script == condition.Script)
            return (original, false);
        bool retiredEmpty = tag.Condition == null && tag.ItemIds.Count == 0 &&
            (definition.Property("script") != null || definition.Property("scriptFile") != null);
        return (tag, retiredEmpty);
    }

    private static DynamicTagCondition? ParseCondition(JObject definition, string owner, string directory)
    {
        string? source = ReadScript(definition, owner, directory);
        if (source == null) return null;
        if (definition["scriptFile"] is JToken file) owner += $" ('{file}')";
        return CompileCondition(source, owner);
    }

    private static string? ReadScript(JObject definition, string owner, string directory)
    {
        var inline = definition.Property("script");
        var file = definition.Property("scriptFile");
        if (inline != null && file != null)
            throw new InvalidDataException($"{owner} cannot use both script and scriptFile.");
        if (inline != null)
        {
            if (inline.Value is not JValue { Value: string script } || string.IsNullOrWhiteSpace(script))
                throw new InvalidDataException($"{owner} requires a nonblank script string.");
            return script;
        }
        if (file == null) return null;
        if (file.Value is not JValue { Value: string relative })
            throw new InvalidDataException($"{owner} requires a nonblank scriptFile path.");
        return ReadScriptFile(relative, owner, directory);
    }

    // Only an explicit shared path can leave the rule folder. Legacy scripts/ stays local.
    private static string ReadScriptFile(string? relative, string owner, string directory)
    {
        if (string.IsNullOrWhiteSpace(relative))
            throw new InvalidDataException($"{owner} requires a nonblank scriptFile path.");
        string root = Path.GetFullPath(directory);
        string? prefix = relative.StartsWith(BuiltInTags.ScriptPrefix, StringComparison.Ordinal) ? BuiltInTags.ScriptPrefix :
            relative.StartsWith(BuiltInTags.CandidatePrefix, StringComparison.Ordinal) ? BuiltInTags.CandidatePrefix : null;
        if (prefix != null)
        {
            string name = relative.Substring(prefix.Length);
            if (name.Length <= 3 || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 ||
                !name.EndsWith(".js", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{owner}: invalid shared script path '{relative}'.");
            // Resolve a saved backup against its own scripts, not the current profile.
            root = Path.Combine(root, ScriptDirectory);
            if (prefix != BuiltInTags.ScriptPrefix && !File.Exists(Path.Combine(root, name)))
            {
                string parent = Directory.GetParent(directory)?.FullName ?? throw new InvalidDataException("Missing script pack root.");
                root = Path.GetFullPath(Path.Combine(parent, prefix));
            }
            relative = name;
        }
        string full;
        try { full = Path.GetFullPath(Path.Combine(root, relative)); }
        catch (Exception error) when (error is ArgumentException || error is NotSupportedException || error is PathTooLongException)
        {
            throw new InvalidDataException($"{owner}: invalid scriptFile path '{relative}'.", error);
        }
        string withinRoot = Path.GetRelativePath(root, full);
        if (Path.IsPathRooted(withinRoot) || withinRoot == ".." || withinRoot.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException($"{owner}: scriptFile '{relative}' leaves the rule directory.");
        if (!File.Exists(full))
            throw new InvalidDataException($"{owner}: script file '{relative}' was not found.");
        string script = File.ReadAllText(full);
        if (string.IsNullOrWhiteSpace(script))
            throw new InvalidDataException($"{owner}: script file '{relative}' is empty.");
        return script;
    }

    private static DynamicTagCondition? CompileCondition(string script, string owner)
    {
        if (LegacyRuleSource.IsRetired(script)) return null;
        try
        {
            return DynamicTagCondition.FromJavaScript(script);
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
        return UniqueStem(stem, used) + ".json";
    }

    private static string UniqueStem(string stem, HashSet<string> used)
    {
        string candidate = stem;
        int suffix = 2;
        while (!used.Add(candidate))
            candidate = stem + "-" + suffix++.ToString(CultureInfo.InvariantCulture);
        return candidate;
    }

    // Keep readable names, including localized words, without path separators, trailing dots
    // or other characters that Windows forbids. A kind-based fallback also migrates old numeric names.
    private static string SemanticStem(string? name, string fallback)
    {
        const int maxLength = 60;
        var builder = new StringBuilder();
        bool hasLetter = false;
        if (name != null)
        {
            for (int i = 0; i < name.Length && builder.Length < maxLength; i++)
            {
                char character = name[i];
                if (!char.IsLetterOrDigit(character))
                {
                    if (builder.Length > 0 && builder[builder.Length - 1] != '-') builder.Append('-');
                    continue;
                }
                if (i > 0 && char.IsLower(name[i - 1]) && char.IsUpper(character))
                {
                    if (builder.Length + 1 == maxLength) break;
                    builder.Append('-');
                }
                builder.Append(char.ToLowerInvariant(character));
                hasLetter |= char.IsLetter(character);
            }
        }
        string stem = hasLetter ? builder.ToString().TrimEnd('-') : fallback;
        return IsReservedFileName(stem) ? fallback + "-" + stem : stem;
    }

    private static string RuleStem(SortRule rule)
    {
        string kind = SemanticStem(rule.Kind.ToString(), "rule");
        return SorterText.IsPreset(rule) ? kind : SemanticStem(rule.DisplayName, kind);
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
        if (BuiltInTags.Find(tag.Reference) is { } original) document["overrides"] = original.Reference;
        if (tag.Distance != null) document["kind"] = nameof(RuleKind.VisualSimilarity);
        if (tag.ItemIds.Count > 0) document["itemIds"] = new JArray(tag.ItemIds);
        if (scriptFile != null) document["scriptFile"] = scriptFile;
        return document;
    }

    internal static SortRule ReadRule(string path)
    {
        var rule = ReadActiveRule(path).Rule ?? throw new InvalidDataException($"Sort rule '{path}' uses only retired JavaScript.");
        if (rule.VisualTagName == null) return rule;
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        try { return rule.BindVisualTag(ReadProfileTags(directory)); }
        catch (ArgumentException ex) { throw new InvalidDataException($"Invalid sort rule '{path}': {ex.Message}", ex); }
    }

    private static (SortRule? Rule, int? Order) ReadActiveRule(string path, bool legacyOrder = true)
    {
        string full = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(full) ?? ".";
        try
        {
            var document = ReadObject(full);
            int? order = legacyOrder ? ReadRuleOrder(document) : null;
            if (document.Property("customTag", StringComparison.OrdinalIgnoreCase) is JProperty reference &&
                (reference.Value is not JValue { Value: string key } || string.IsNullOrWhiteSpace(key)))
                throw new InvalidDataException("customTag requires a nonblank tag reference.");
            var rule = document.ToObject<RuleDocument>(JsonSerializer.Create(new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                TypeNameHandling = TypeNameHandling.None,
            }));
            var parsed = ParseRule(rule, Path.GetFileNameWithoutExtension(full), directory);
            if (parsed != null) parsed.SourcePath = full;
            return (parsed, order);
        }
        catch (Exception error) when (error is JsonException || error is InvalidDataException)
        {
            throw new InvalidDataException($"Invalid sort rule '{path}': {error.Message}", error);
        }
    }

    private static int? ReadRuleOrder(JObject document)
    {
        var property = document.Property("order");
        if (property == null) return null;
        // JsonTextReader represents JSON integers as Int64, or BigInteger beyond that range.
        if (property.Value is JValue { Type: JTokenType.Integer, Value: long value } && value >= int.MinValue && value <= int.MaxValue)
            return (int)value;
        throw new InvalidDataException("The order field must be a signed 32-bit JSON integer.");
    }

    private static SortRule? ParseRule(RuleDocument? rule, string? fallbackName, string directory)
    {
        if (rule?.Kind == null || !Enum.TryParse(rule.Kind, true, out RuleKind kind) ||
            !string.Equals(kind.ToString(), rule.Kind, StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(typeof(RuleKind), kind))
            throw new InvalidDataException($"Unknown sort rule '{rule?.Kind}'.");
        string? name = string.IsNullOrWhiteSpace(rule.Name) ? fallbackName : rule.Name;
        if (rule.CustomTag != null && kind != RuleKind.VisualSimilarity)
            throw new InvalidDataException("A top-level customTag requires kind VisualSimilarity.");
        if (kind == RuleKind.Group)
        {
            if (rule.OrderedValues is { Length: > 0 }) throw new InvalidDataException("Use groups for a Group rule.");
            if (rule.Groups is not JArray { Count: > 0 } groups) throw new InvalidDataException("A Group rule requires a nonempty groups array.");
            if (rule.Script != null || rule.ScriptFile != null) throw new InvalidDataException("A Group rule cannot use a top-level script.");
            var activeGroups = groups.Select(group => ParseGroup(group, directory)).OfType<RuleGroup>().ToArray();
            return activeGroups.Length == 0 ? null : new SortRule(activeGroups, rule.Descending, name);
        }
        if (kind == RuleKind.VisualSimilarity)
            return ParseVisualSimilarity(rule, name, directory);
        if (rule.Groups != null) throw new InvalidDataException("The groups field requires kind Group.");
        if (rule.Script != null || rule.ScriptFile != null) throw new InvalidDataException($"Rule '{kind}' does not accept a top-level script.");
        if (rule.OrderedValues is { Length: > 0 } && kind is RuleKind.IdCluster or RuleKind.IdSimilarity or RuleKind.Weight or RuleKind.Value or RuleKind.Condition or RuleKind.Count or RuleKind.RegistryOrder or
            RuleKind.AmmoRounds or RuleKind.AmmoMaxRounds or RuleKind.BatteryCharge or RuleKind.BatteryMaxCharge or RuleKind.LiquidTotal or RuleKind.LiquidCapacity or RuleKind.LiquidContents or
            RuleKind.ContainerGroup or RuleKind.LiquidContainerGroup)
            throw new InvalidDataException($"Rule '{kind}' does not accept orderedValues.");
        return new SortRule(kind, rule.Descending, rule.OrderedValues, name);
    }

    private static SortRule? ParseVisualSimilarity(RuleDocument rule, string? name, string directory)
    {
        if (rule.Groups != null || rule.OrderedValues is { Length: > 0 })
            throw new InvalidDataException("VisualSimilarity cannot use groups or orderedValues.");
        if (rule.CustomTag != null)
        {
            if (rule.Script != null || rule.ScriptFile != null)
                throw new InvalidDataException("VisualSimilarity cannot combine customTag with script or scriptFile.");
            return SortRule.FromVisualTag(rule.CustomTag.Trim(), rule.Descending, name);
        }
        if (rule.Script != null && rule.ScriptFile != null)
            throw new InvalidDataException("VisualSimilarity cannot use both script and scriptFile.");
        string script = rule.Script != null
            ? ParseVisualScript(rule.Script, "VisualSimilarity rule")
            : ReadScriptFile(rule.ScriptFile, "VisualSimilarity rule", directory);
        if (LegacyRuleSource.IsRetired(script)) return null;
        try
        {
            return SortRule.VisualSimilarity(script, rule.Descending, name);
        }
        catch (Exception error) when (error is ArgumentException || error is FormatException)
        {
            string source = rule.ScriptFile == null ? "" : $" ('{rule.ScriptFile}')";
            throw new InvalidDataException($"VisualSimilarity rule{source}: {error.Message}", error);
        }
    }

    private static string ParseVisualScript(JToken? token, string owner)
    {
        if (token is not JValue { Value: string script } || string.IsNullOrWhiteSpace(script))
            throw new InvalidDataException($"{owner} requires a nonblank script string.");
        return script;
    }

    private static RuleGroup? ParseGroup(JToken token, string directory)
    {
        if (token is not JObject group || group["name"] is not JValue { Value: string name } || string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException("Each group needs a nonblank name.");
        int scripts = (group.Property("script") != null ? 1 : 0) + (group.Property("scriptFile") != null ? 1 : 0);
        int matches = group.Property("match") != null ? 1 : 0;
        if (group.Count != 2 || scripts + matches != 1)
            throw new InvalidDataException($"Group '{name}' requires exactly one of match, script or scriptFile, and no other fields.");
        if (scripts == 1)
        {
            var condition = ParseCondition(group, $"Group '{name}'", directory);
            return condition == null ? null : new RuleGroup(name, condition);
        }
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

    private static JObject SerializeGroup(RuleGroup group, string? scriptFile, Func<string, string> tagReference)
    {
        var document = new JObject { ["name"] = group.Name };
        if (group.Condition != null)
            document["scriptFile"] = scriptFile;
        else
            document["match"] = new JObject(group.Match.Select(pair => new JProperty(pair.Key.ToString(),
                new JArray(pair.Key == RuleMatchField.CustomTag ? pair.Value.Select(tagReference) : pair.Value))));
        return document;
    }

    internal static void Save(string directory, SortProfile profile)
    {
        lock (typeof(ProfileStore))
        {
            directory = Path.GetFullPath(directory);
            directory = directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (Directory.GetParent(directory) == null) throw new IOException("A rule directory needs a parent for its backup.");
            string backup = directory + ".bak";
            string staging = directory + ".tmp-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(staging);
            try
            {
                // The directory is a library, not just the active profile. Only rebuild player tags.
                if (Directory.Exists(directory)) CopyFiles(directory, staging, skipTagDefinitions: true);
                string scriptDirectory = Path.Combine(staging, ScriptDirectory);
                var usedRules = new HashSet<string>(Directory.EnumerateFiles(staging, "*.json")
                    .Select(path => Path.GetFileNameWithoutExtension(path)), StringComparer.OrdinalIgnoreCase)
                {
                    Path.GetFileNameWithoutExtension(EnabledFile), Path.GetFileNameWithoutExtension(CustomNames.FileName)
                };
                var enabled = new JArray();
                var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var savedRules = new List<(SortRule Rule, string Path)>();
                var usedScripts = new HashSet<string>(BuiltInTags.Definitions.Select(tag => Path.GetFileNameWithoutExtension(tag.Reference)), StringComparer.OrdinalIgnoreCase);
                var savedTags = profile.CustomTags.Where(tag => !tag.ExternalDefault && !ReferenceEquals(tag, BuiltInTags.Find(tag.Reference))).ToArray();
                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var files = new Dictionary<CustomTag, string>();
                var references = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                // Reserve existing filenames before deriving any new ones, including after a rename.
                bool HasFile(CustomTag tag) => tag.Reference != tag.Name && tag.Reference.StartsWith("./rules/tags/", StringComparison.Ordinal)
                    && tag.Reference.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
                foreach (var tag in savedTags.OrderByDescending(HasFile))
                {
                    string file = HasFile(tag) ? Path.GetFileName(tag.Reference) : TagFileName(tag.Name, usedNames);
                    usedNames.Add(Path.GetFileNameWithoutExtension(file));
                    files.Add(tag, file);
                    string key = BuiltInTags.Find(tag.Reference)?.Reference ?? "./rules/tags/" + file;
                    references[tag.Name] = references[tag.Reference] = key;
                }
                foreach (var tag in profile.CustomTags.Where(tag => !files.ContainsKey(tag))) references.TryAdd(tag.Name, tag.Reference);
                string TagReference(string key) => references.TryGetValue(key, out var path) ? path : BuiltInTags.LegacyPath(key) ?? key;
                foreach (var rule in profile.Rules)
                {
                    if (rule.VisualTagName == null && rule.Script != null && LegacyRuleSource.IsRetired(rule.Script)) continue;
                    var activeGroups = rule.Groups.Where(group => group.Condition is not { UsesItemSnapshot: false }).ToArray();
                    if (rule.Kind == RuleKind.Group && activeGroups.Length == 0) continue;

                    string? sourcePath = rule.SourcePath;
                    bool reuse = sourcePath != null && string.Equals(Path.GetDirectoryName(sourcePath), directory, StringComparison.OrdinalIgnoreCase) &&
                        IsDefinition(sourcePath) && File.Exists(sourcePath) && claimed.Add(sourcePath);
                    string stem = reuse ? Path.GetFileNameWithoutExtension(sourcePath!) : UniqueStem(RuleStem(rule), usedRules);
                    var groups = new JArray();
                    foreach (var group in activeGroups)
                    {
                        string? groupScript = group.Condition == null ? null : WriteScript(scriptDirectory,
                            stem + "-" + SemanticStem(group.Name, "group"), group.Condition.Script, usedScripts);
                        groups.Add(SerializeGroup(group, groupScript, TagReference));
                    }
                    string? scriptFile = rule.VisualTagName != null || rule.Script == null ? null : WriteScript(scriptDirectory, stem, rule.Script, usedScripts);
                    var document = JObject.FromObject(new RuleDocument
                    {
                        Name = SorterText.IsPreset(rule) && rule.Kind != RuleKind.Group ? "rule.name." + rule.Kind : rule.DisplayName ?? rule.Kind.ToString(),
                        Kind = rule.Kind.ToString(),
                        Descending = rule.Descending,
                        OrderedValues = rule.OrderedValues.Count > 0 ? rule.OrderedValues.ToArray() : null,
                        Groups = groups.Count == 0 ? null : groups,
                        CustomTag = rule.VisualTagReference is string key ? TagReference(key) : null,
                        ScriptFile = scriptFile,
                    });
                    string fileName = reuse ? Path.GetFileName(sourcePath!) : stem + ".json";
                    string json = document.ToString(Formatting.Indented) + Environment.NewLine;
                    string target = Path.Combine(directory, fileName);
                    claimed.Add(target);
                    enabled.Add(fileName);
                    savedRules.Add((rule, target));
                    File.WriteAllText(Path.Combine(staging, fileName), json);
                }
                var manifest = new JObject { ["enabled"] = enabled };
                File.WriteAllText(Path.Combine(staging, EnabledFile), manifest.ToString(Formatting.Indented) + Environment.NewLine);

                if (savedTags.Length > 0)
                {
                    string tagDirectory = Path.Combine(staging, TagDirectory);
                    Directory.CreateDirectory(tagDirectory);
                    foreach (var tag in savedTags)
                    {
                        string? source = tag.VisualScript ?? (tag.Condition is { UsesItemSnapshot: true } condition ? condition.Script : null);
                        string? scriptFile = source == null ? null : WriteScript(scriptDirectory, "tag-" + SemanticStem(tag.Name, "condition"), source, usedScripts);
                        string name = files[tag];
                        File.WriteAllText(Path.Combine(tagDirectory, name), SerializeTag(tag, scriptFile).ToString(Formatting.Indented) + Environment.NewLine);
                    }
                }

                if (Directory.Exists(directory))
                {
                    // Keep the previous set intact until all new files have been written.
                    if (Directory.Exists(backup)) Directory.Delete(backup, recursive: true);
                    try
                    {
                        Directory.Move(directory, backup);
                        Directory.Move(staging, directory);
                    }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                    {
                        // A browser may allow file updates while blocking a directory rename.
                        // Preserve the previous files in .bak before replacing any file in place.
                        if (Directory.Exists(backup)) CopyFiles(backup, directory);
                        else CopyFiles(directory, backup);
                        SaveInPlace(directory, staging);
                    }
                }
                else Directory.Move(staging, directory);
                foreach (var saved in savedRules) saved.Rule.SourcePath ??= saved.Path;
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            }
        }
    }

    // Never overwrite a candidate, a hand-edited file or a script still used by rules.bak.
    // Reuse the same version on an unchanged save, and allocate a new name for an edit.
    private static string WriteScript(string directory, string stem, string script, HashSet<string> used)
    {
        Directory.CreateDirectory(directory);
        while (true)
        {
            string name = UniqueStem(stem, used) + ".js";
            string path = Path.Combine(directory, name);
            if (File.Exists(path))
            {
                if (File.ReadAllText(path) != script) continue;
            }
            else
            {
                using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var writer = new StreamWriter(output);
                writer.Write(script);
            }
            return BuiltInTags.ScriptPrefix + name;
        }
    }

    // Fallback for a directory rename blocked by a browser or indexer: replace the known files
    // in place and remove files that belonged only to the previous profile.
    private static void SaveInPlace(string directory, string staging)
    {
        CopyFiles(staging, directory);
        RemoveStaleFiles(staging, directory, ".", "*.json");
        RemoveStaleFiles(staging, directory, TagDirectory, "*.json");
        RemoveStaleFiles(staging, directory, ScriptDirectory, "*.js");
    }

    private static void CopyFiles(string from, string to, bool skipTagDefinitions = false)
    {
        Directory.CreateDirectory(to);
        foreach (string source in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            if (skipTagDefinitions && string.Equals(Path.GetDirectoryName(source), Path.Combine(from, TagDirectory), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetExtension(source), ".json", StringComparison.OrdinalIgnoreCase)) continue;
            string target = Path.Combine(to, Path.GetRelativePath(from, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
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
        [JsonProperty("customTag", NullValueHandling = NullValueHandling.Ignore)]
        public string? CustomTag { get; set; }
        [JsonProperty("script", NullValueHandling = NullValueHandling.Ignore)]
        public string? Script { get; set; }
        [JsonProperty("scriptFile", NullValueHandling = NullValueHandling.Ignore)]
        public string? ScriptFile { get; set; }
    }
}
