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
        var rules = new List<SortRule>();
        foreach (string path in Directory.EnumerateFiles(directory, "*.json").OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
            rules.Add(ReadRule(path));
        string pathToTags = Path.Combine(directory, TagDirectory, TagFileName);
        if (!File.Exists(pathToTags)) return new SortProfile(rules);

        try
        {
            using var stream = File.OpenText(pathToTags);
            using var reader = new JsonTextReader(stream) { DateParseHandling = DateParseHandling.None };
            var definitions = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            while (reader.Read())
                if (reader.TokenType != JsonToken.Comment) throw new InvalidDataException("Unexpected content after the definitions object.");

            var tags = new List<CustomTag>();
            foreach (var property in definitions.Properties())
            {
                if (property.Value is not JArray ids || ids.Any(id => id.Type != JTokenType.String))
                    throw new InvalidDataException($"Custom tag '{property.Name}' requires an array of item ID strings.");
                tags.Add(new CustomTag(property.Name, ids.Values<string>().Select(id => id!)));
            }
            return new SortProfile(rules, tags);
        }
        catch (Exception error) when (error is JsonException || error is InvalidDataException || error is ArgumentException)
        {
            throw new InvalidDataException($"Invalid custom tag definitions '{pathToTags}': {error.Message}", error);
        }
    }

    internal static SortRule ReadRule(string path)
    {
        try
        {
            var document = JsonConvert.DeserializeObject<RuleDocument>(File.ReadAllText(path), new JsonSerializerSettings
            {
                DateParseHandling = DateParseHandling.None,
                TypeNameHandling = TypeNameHandling.None,
            });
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
        if (token is not JObject group || group["name"]?.Type != JTokenType.String ||
            string.IsNullOrWhiteSpace((string?)group["name"]) || group["match"] is not JObject { Count: > 0 } criteria ||
            group.Properties().Any(property => property.Name != "name" && property.Name != "match"))
            throw new InvalidDataException("Each group needs a nonblank name and a nonempty match object.");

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
        return new RuleGroup((string)group["name"]!, match);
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
                        Groups = rule.Groups.Count == 0 ? null : new JArray(rule.Groups.Select(group => new JObject
                        {
                            ["name"] = group.Name,
                            ["match"] = new JObject(group.Match.Select(pair => new JProperty(pair.Key.ToString(), new JArray(pair.Value))))
                        })),
                    };
                    File.WriteAllText(Path.Combine(staging, filename), JsonConvert.SerializeObject(document, Formatting.Indented) + Environment.NewLine);
                }

                if (profile.CustomTags.Count > 0)
                {
                    var definitions = new JObject(profile.CustomTags.Select(tag => new JProperty(tag.Name, new JArray(tag.ItemIds))));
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
