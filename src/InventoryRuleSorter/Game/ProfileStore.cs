using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace InventoryRuleSorter;

internal static class ProfileStore
{
    private const string TagDirectory = "tags";
    private const string TagFileName = "definitions.json";

    internal static SortProfile Load(string directory)
    {
        lock (typeof(ProfileStore))
            return Directory.Exists(directory) ? ReadRules(directory) : SortProfile.Empty;
    }

    private static SortProfile ReadRules(string directory)
    {
        var rules = ReadRuleFiles(directory);
        string pathToTags = Path.Combine(directory, TagDirectory, TagFileName);
        var tags = Array.Empty<CustomTag>();
        if (File.Exists(pathToTags))
        {
            try
            {
                tags = ReadObject(pathToTags).Properties().Select(ParseTag).ToArray();
            }
            catch (Exception error) when (error is JsonException || error is InvalidDataException || error is ArgumentException)
            {
                throw new InvalidDataException($"Invalid custom tag definitions '{pathToTags}': {error.Message}", error);
            }
        }
        try
        {
            return new SortProfile(rules, tags);
        }
        catch (ArgumentException error)
        {
            string source = tags.Length == 0 ? $"'{directory}'" : $"'{directory}' (tag definitions: '{pathToTags}')";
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

    private static CustomTag ParseTag(JProperty property)
    {
        string name = property.Name;
        if (property.Value is JArray staticIds) return new CustomTag(name, ParseItemIds(name, staticIds));

        if (property.Value is not JObject definition)
            throw new InvalidDataException($"Custom tag '{name}' must be an item ID array or a script object.");
        foreach (var field in definition.Properties())
            if (field.Name != "itemIds" && field.Name != "script")
                throw new InvalidDataException($"Unknown field '{field.Name}' in custom tag '{name}'.");

        var itemIds = definition["itemIds"] is JToken ids ? ParseItemIds(name, ids) : Array.Empty<string>();
        return new CustomTag(name, itemIds, ParseScript(definition["script"], $"Custom tag '{name}'"));
    }

    private static DynamicTagCondition ParseScript(JToken? token, string owner)
    {
        if (token is not JValue { Value: string script } || string.IsNullOrWhiteSpace(script))
            throw new InvalidDataException($"{owner} requires a nonblank script string.");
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

    private static JProperty SerializeTag(CustomTag tag)
    {
        var ids = new JArray(tag.ItemIds);
        if (tag.Condition == null) return new JProperty(tag.Name, ids);
        return new JProperty(tag.Name, new JObject
        {
            ["itemIds"] = ids,
            ["script"] = tag.Condition.Script,
        });
    }

    internal static SortRule ReadRule(string path)
    {
        try
        {
            var document = ReadObject(path).ToObject<RuleDocument>(JsonSerializer.Create(new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                TypeNameHandling = TypeNameHandling.None,
            }));
            return ParseRule(document, Path.GetFileNameWithoutExtension(path));
        }
        catch (Exception error) when (error is JsonException || error is InvalidDataException)
        {
            throw new InvalidDataException($"Invalid sort rule '{path}': {error.Message}", error);
        }
    }

    private static SortRule ParseRule(RuleDocument? rule, string? fallbackName = null)
    {
        if (rule?.Kind == null || !Enum.TryParse(rule.Kind, true, out RuleKind kind) ||
            !string.Equals(kind.ToString(), rule.Kind, StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(typeof(RuleKind), kind))
            throw new InvalidDataException($"Unknown sort rule '{rule?.Kind}'.");
        string? name = string.IsNullOrWhiteSpace(rule.Name) ? fallbackName : rule.Name;
        if (kind == RuleKind.Group)
        {
            if (rule.OrderedValues is { Length: > 0 }) throw new InvalidDataException("Use groups for a Group rule.");
            if (rule.Groups is not JArray { Count: > 0 } groups) throw new InvalidDataException("A Group rule requires a nonempty groups array.");
            return new SortRule(groups.Select(ParseGroup), rule.Descending, name);
        }
        if (rule.Groups != null) throw new InvalidDataException("The groups field requires kind Group.");
        if (rule.OrderedValues is { Length: > 0 } && kind is RuleKind.Weight or RuleKind.Value or RuleKind.Condition or RuleKind.Count or RuleKind.RegistryOrder or
            RuleKind.AmmoRounds or RuleKind.AmmoMaxRounds or RuleKind.BatteryCharge or RuleKind.BatteryMaxCharge or RuleKind.LiquidTotal or RuleKind.LiquidCapacity or RuleKind.LiquidContents)
            throw new InvalidDataException($"Rule '{kind}' does not accept orderedValues.");
        return new SortRule(kind, rule.Descending, rule.OrderedValues, name);
    }

    private static RuleGroup ParseGroup(JToken token)
    {
        if (token is not JObject group || group["name"] is not JValue { Value: string name } || string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException("Each group needs a nonblank name.");
        if (group.Count != 2 || (group.Property("match") == null && group.Property("script") == null))
            throw new InvalidDataException($"Group '{name}' requires exactly one of match or script, and no other fields.");

        if (group.Property("script") is JProperty script)
            return new RuleGroup(name, ParseScript(script.Value, $"Group '{name}'"));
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

    private static JObject SerializeGroup(RuleGroup group)
    {
        var document = new JObject { ["name"] = group.Name };
        if (group.Condition != null)
            document["script"] = group.Condition.Script;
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
                int digits = Math.Max(4, profile.Rules.Count.ToString(CultureInfo.InvariantCulture).Length);
                for (int i = 0; i < profile.Rules.Count; i++)
                {
                    var rule = profile.Rules[i];
                    string position = (i + 1).ToString("D" + digits, CultureInfo.InvariantCulture);
                    string filename = $"{position}.json";
                    var document = new RuleDocument
                    {
                        Name = rule.DisplayName ?? rule.Kind.ToString(),
                        Kind = rule.Kind.ToString(),
                        Descending = rule.Descending,
                        OrderedValues = rule.OrderedValues.Count > 0 ? rule.OrderedValues.ToArray() : null,
                        Groups = rule.Groups.Count == 0 ? null : new JArray(rule.Groups.Select(SerializeGroup)),
                    };
                    File.WriteAllText(Path.Combine(staging, filename), JsonConvert.SerializeObject(document, Formatting.Indented) + Environment.NewLine);
                }

                if (profile.CustomTags.Count > 0)
                {
                    var definitions = new JObject(profile.CustomTags.Select(SerializeTag));
                    string tagDirectory = Path.Combine(staging, TagDirectory);
                    Directory.CreateDirectory(tagDirectory);
                    File.WriteAllText(Path.Combine(tagDirectory, TagFileName), definitions.ToString(Formatting.Indented) + Environment.NewLine);
                }

                if (Directory.Exists(directory))
                {
                    // Keep the previous set intact until all new files have been written.
                    if (Directory.Exists(backup)) Directory.Delete(backup, recursive: true);
                    Directory.Move(directory, backup);
                }
                try
                {
                    Directory.Move(staging, directory);
                }
                catch
                {
                    if (!Directory.Exists(directory) && Directory.Exists(backup))
                        Directory.Move(backup, directory);
                    throw;
                }
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            }
        }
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
