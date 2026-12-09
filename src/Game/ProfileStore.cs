using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace InventoryRuleSorter;

internal static class ProfileStore
{
    private const int LegacySchema = 1;

    internal static SortProfile LoadOrCreate(string directory, string legacyPath)
    {
        lock (typeof(ProfileStore))
        {
            // Recover the last profile if the game stopped during a directory swap.
            string backup = directory + ".bak";
            if (!Directory.Exists(directory) && Directory.Exists(backup))
                Directory.Move(backup, directory);

            if (Directory.Exists(directory)) return Load(directory);
            var profile = File.Exists(legacyPath) ? LoadLegacy(legacyPath) : SortProfile.Default;
            Save(directory, profile);
            return Load(directory);
        }
    }

    private static SortProfile Load(string directory)
    {
        var rules = new List<SortRule>();
        foreach (string path in Directory.EnumerateFiles(directory, "*.json").OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var document = JsonConvert.DeserializeObject<RuleDocument>(File.ReadAllText(path));
                rules.Add(ParseRule(document, Path.GetFileNameWithoutExtension(path)));
            }
            catch (Exception error) when (error is JsonException || error is InvalidDataException)
            {
                throw new InvalidDataException($"Invalid sort rule '{path}': {error.Message}", error);
            }
        }
        return new SortProfile(rules);
    }

    private static SortProfile LoadLegacy(string path)
    {
        var document = JsonConvert.DeserializeObject<LegacyDocument>(File.ReadAllText(path));
        if (document?.Version != LegacySchema || document.Rules == null)
            throw new InvalidDataException($"Unsupported or missing rule profile schema in '{path}'.");

        var rules = new List<SortRule>();
        foreach (var rule in document.Rules)
        {
            if (string.Equals(rule?.Kind, "VanillaFirst", StringComparison.OrdinalIgnoreCase)) continue;
            rules.Add(ParseRule(rule));
        }
        return new SortProfile(rules);
    }

    private static SortRule ParseRule(RuleDocument? rule, string? fallbackName = null)
    {
        if (rule?.Kind == null || !Enum.TryParse(rule.Kind, true, out RuleKind kind) ||
            !string.Equals(kind.ToString(), rule.Kind, StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(typeof(RuleKind), kind))
            throw new InvalidDataException($"Unknown sort rule '{rule?.Kind}'.");
        string? name = string.IsNullOrWhiteSpace(rule.Name) ? fallbackName : rule.Name;
        return new SortRule(kind, rule.Descending, rule.OrderedValues, name);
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
                    };
                    File.WriteAllText(Path.Combine(staging, filename), JsonConvert.SerializeObject(document, Formatting.Indented) + Environment.NewLine);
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

    private sealed class LegacyDocument
    {
        [JsonProperty("version")]
        public int Version { get; set; }
        [JsonProperty("rules")]
        public RuleDocument?[]? Rules { get; set; }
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
    }
}
