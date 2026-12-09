using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace InventoryRuleSorter;

internal static class ProfileStore
{
    private const int Schema = 1;

    internal static SortProfile Load(string path)
    {
        if (!File.Exists(path)) return SortProfile.Default;
        var document = JsonConvert.DeserializeObject<ProfileDocument>(File.ReadAllText(path));
        if (document?.Version != Schema || document.Rules == null)
            throw new InvalidDataException("Unsupported or missing rule profile schema.");

        var rules = new List<SortRule>();
        foreach (var rule in document.Rules)
        {
            // Version 1 profiles may contain the retired, standalone base-game rule.
            if (string.Equals(rule?.Kind, "VanillaFirst", StringComparison.OrdinalIgnoreCase))
                continue;
            if (rule?.Kind == null || !Enum.TryParse(rule.Kind, true, out RuleKind kind) ||
                !string.Equals(kind.ToString(), rule.Kind, StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(typeof(RuleKind), kind))
                throw new InvalidDataException($"Unknown sort rule '{rule?.Kind}'.");
            rules.Add(new SortRule(kind, rule.Descending, rule.OrderedValues));
        }
        return new SortProfile(rules);
    }

    internal static void Save(string path, SortProfile profile)
    {
        var document = new ProfileDocument
        {
            Version = Schema,
            Rules = profile.Rules.Select(rule => new RuleDocument
            {
                Kind = rule.Kind.ToString(),
                Descending = rule.Descending,
                OrderedValues = rule.OrderedValues.Count > 0 ? rule.OrderedValues.ToArray() : null,
            }).ToArray(),
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonConvert.SerializeObject(document, Formatting.Indented) + Environment.NewLine);
        if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
        else File.Move(temp, path);
    }

    private sealed class ProfileDocument
    {
        [JsonProperty("version")]
        public int Version { get; set; }
        [JsonProperty("rules")]
        public RuleDocument[]? Rules { get; set; }
    }

    private sealed class RuleDocument
    {
        [JsonProperty("kind")]
        public string? Kind { get; set; }
        [JsonProperty("descending")]
        public bool Descending { get; set; }
        [JsonProperty("orderedValues", NullValueHandling = NullValueHandling.Ignore)]
        public string[]? OrderedValues { get; set; }
    }
}
