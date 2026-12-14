using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace InventoryRuleSorter;

// Locale files are display data only. Script references and saved names never come from a translation.
internal sealed class SorterText
{
    internal const string Auto = "auto";
    private const string English = "en_us";
    private static readonly Regex Id = new(@"\A[a-z0-9]{1,16}(?:_[a-z0-9]{1,16})*\z", RegexOptions.CultureInvariant);
    private static readonly string[] Sections = { "", "tags/", "rules/" };
    private static readonly Dictionary<string, string> Fallback = Embedded(English, Sections);
    // Historical presets stored their Chinese labels in `name`. Match against the original,
    // not a player-edited translation file, so updating a translation cannot rename a rule.
    private static readonly Dictionary<string, string> PresetNames = Embedded("zh_cn", "rules/");
    private readonly string root;
    private readonly string pluginDirectory;
    private readonly Dictionary<string, string> defaults = new(StringComparer.Ordinal);
    private readonly Action<string>? warn;
    private readonly Dictionary<string, Dictionary<string, string>> catalogs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> aliases = new(StringComparer.Ordinal);
    private Dictionary<string, string> selected = Fallback;
    private string? gameLanguage;

    internal SorterText(string pluginDirectory, string preference, string? gameLanguage, Action<string>? warn = null)
    {
        this.pluginDirectory = pluginDirectory;
        root = Path.Combine(pluginDirectory, "Lang");
        this.warn = warn;
        this.gameLanguage = gameLanguage;
        Reload(preference);
    }

    internal string Choice { get; private set; } = Auto;
    internal string Language { get; private set; } = English;
    internal IReadOnlyList<string> Choices { get; private set; } = Array.Empty<string>();

    internal void Reload(string preference)
    {
        catalogs.Clear();
        aliases.Clear();
        catalogs[English] = new(StringComparer.Ordinal);
        foreach (string section in Sections)
        {
            string directory = Path.Combine(root, section);
            if (!Directory.Exists(directory)) continue;
            try
            {
                foreach (string path in Directory.GetFiles(directory, "*.json").OrderBy(p => p, StringComparer.Ordinal))
                {
                    string id = Normalize(Path.GetFileNameWithoutExtension(path));
                    if (id == Auto || id.Length > 48 || !Id.IsMatch(id)) continue;
                    try
                    {
                        using var file = File.OpenText(path);
                        var entries = Read(file, section, path, warn);
                        if (!catalogs.TryGetValue(id, out var catalog)) catalogs[id] = catalog = new(StringComparer.Ordinal);
                        foreach (var pair in entries) catalog[pair.Key] = pair.Value;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                    {
                        warn?.Invoke($"Could not read language file '{path}': {ex.Message}");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warn?.Invoke($"Could not list languages in '{directory}': {ex.Message}");
            }
        }
        defaults.Clear();
        CustomNames.Load(pluginDirectory, (id, key, label) =>
        {
            if (id == CustomNames.Default) defaults[key] = label;
            else if (catalogs.TryGetValue(id, out var catalog)) catalog[key] = label;
        }, warn);
        Choices = new[] { Auto }.Concat(catalogs.Keys.OrderBy(id => id, StringComparer.Ordinal)).ToArray();
        foreach (string id in Choices.Skip(1))
        {
            if (catalogs[id].TryGetValue("language.name", out string? name)) aliases.TryAdd(Normalize(name), id);
            if (catalogs[id].TryGetValue("language.aliases", out string? alternatives))
                foreach (string alias in alternatives.Split(','))
                    if (!string.IsNullOrWhiteSpace(alias)) aliases.TryAdd(Normalize(alias), id);
        }
        Select(preference);
    }

    internal void FollowGame(string? current)
    {
        if (gameLanguage == current) return;
        gameLanguage = current;
        if (Choice == Auto) Select(Auto);
    }

    internal void Select(string preference)
    {
        string id = Normalize(preference);
        Choice = id == Auto ? Auto : Resolve(id);
        Language = Choice == Auto ? Resolve(Normalize(gameLanguage)) : Choice;
        selected = catalogs[Language];
    }

    internal string LanguageName(string id) => id == Auto ? Get("language.auto") :
        catalogs[id].TryGetValue("language.name", out var name) ? name : id == English ? Fallback["language.name"] : id;

    internal static string Normalize(string? value) => (value ?? string.Empty).Trim().Replace('-', '_').ToLowerInvariant();

    private string Resolve(string id)
    {
        if (id.EndsWith(".json", StringComparison.Ordinal)) id = id.Substring(0, id.Length - 5);
        if (catalogs.ContainsKey(id)) return id;
        if (aliases.TryGetValue(id, out string? language)) return language;
        if (id == "zh" || id.StartsWith("zh_", StringComparison.Ordinal) || id.Contains("中文") || id.Contains("chinese", StringComparison.Ordinal))
            return catalogs.ContainsKey("zh_cn") ? "zh_cn" : English;
        int separator = id.IndexOf('_');
        if (separator > 0 && catalogs.ContainsKey(id.Substring(0, separator))) return id.Substring(0, separator);
        if (id.Length is 2 or 3 && id != "en")
        {
            var matches = catalogs.Keys.Where(key => key.StartsWith(id + "_", StringComparison.Ordinal)).Take(2).ToArray();
            if (matches.Length == 1) return matches[0];
        }
        return English;
    }

    internal string Get(string key, params object[] args) => Lookup(key, args) ?? key;

    internal string Diagnostic(Exception error, string fallback)
    {
        for (Exception? cause = error; cause != null; cause = cause.InnerException)
        {
            if (cause.Data[typeof(SortDiagnostic)] is not SortDiagnostic diagnostic) continue;
            if (diagnostic.Args is [string key] && BuiltInTags.Find(key) is { } tag)
                return Get(diagnostic.Key, TagName(tag));
            return Get(diagnostic.Key, diagnostic.Args);
        }
        return Get(fallback);
    }

    private string? Lookup(string key, params object[] args)
    {
        if (TryRender(selected, key, args, out string value)) return value;
        if (Language != English && TryRender(catalogs[English], key, args, out value)) return value;
        return TryRender(Fallback, key, args, out value) ? value : null;
    }

    private static bool TryRender(Dictionary<string, string> catalog, string key, object[] args, out string value)
    {
        value = string.Empty;
        if (!catalog.TryGetValue(key, out var format)) return false;
        if (args.Length == 0 && !format.Contains('{') && !format.Contains('}')) { value = format; return true; }
        try
        {
            value = string.Format(CultureInfo.CurrentCulture, format, args);
            return true;
        }
        catch (FormatException) { return false; }
    }

    internal void RegisterNames(SortProfile profile, IEnumerable<SortRule> candidates) =>
        CustomNames.Register(pluginDirectory, profile, candidates, warn);

    internal static bool IsPreset(SortRule rule)
    {
        string key = "rule.name." + rule.Kind;
        string? name = rule.DisplayName;
        return name == null || name == key || name == rule.Kind.ToString() || name == PresetNames[key] || name == Fallback[key] ||
            (rule.Kind == RuleKind.VisualSimilarity && name is BuiltInTags.LegacyVisual or "视觉同类相邻（JS）");
    }

    internal string RuleName(SortRule rule)
    {
        if (IsPreset(rule)) return Get("rule.name." + rule.Kind);
        // The tag editor can change the rule kind without changing its stored name.
        string name = rule.DisplayName!;
        return CustomName(CustomNames.RuleKey(rule), name, "rule.name.");
    }

    internal string RuleDescription(RuleKind kind) => Lookup("rule.description." + kind) ?? Get("rule.description.default");

    internal string RuleDetails(SortRule rule, List<CustomTag> tags)
    {
        if (rule.VisualTagReference is not string key) return RuleDescription(rule.Kind);
        var tag = tags.Find(item => item.MatchesKey(key));
        if (tag == null) return Get("rule.missing", key);
        string label = Get("rule.tagReference", TagName(tag));
        return HasStockScript(tag) ? Get("rule.tagDetails", label, RuleDescription(rule.Kind)) : label;
    }

    internal string ValueName(RuleKind kind, string id, string? original = null) =>
        Lookup("rule.value." + kind + "." + id.Trim().ToLowerInvariant()) ?? original ?? id;

    internal string PreviewDetails(ItemInfo item)
    {
        string none = Get("preview.noValue");
        return Get("preview.details", ValueName(RuleKind.ModName, item.ModId, item.ModName),
            item.Category.Length == 0 ? none : ValueName(RuleKind.Category, item.Category),
            item.EquipmentSlot.Length == 0 ? none : ValueName(RuleKind.EquipmentSlot, item.EquipmentSlot));
    }

    internal string StyleName(MaterialScreen.Style style) =>
        TryRender(selected, "style.pack." + style.Id, Array.Empty<object>(), out var name) ? name : style.Name(Language);

    internal string KeyName(KeyCode key)
    {
        if (key == KeyCode.None) return Get("container.none");
        string name = key switch
        {
            KeyCode.LeftCommand => "LeftCommand",
            KeyCode.RightCommand => "RightCommand",
            _ => key.ToString()
        };
        if (Lookup("key." + name) is { } label) return label;
        // Unity uses ASCII numbers for printable keys and contiguous ranges for device buttons.
        int code = (int)key;
        if (code is >= 33 and <= 126 && key is not (>= KeyCode.A and <= KeyCode.Z)) return ((char)code).ToString();
        if (key is >= KeyCode.Keypad0 and <= KeyCode.KeypadEquals)
        {
            string symbol = key == KeyCode.KeypadEnter ? KeyName(KeyCode.Return) :
                "0123456789./*-+ ="[code - (int)KeyCode.Keypad0].ToString();
            return Get("key.Keypad", symbol);
        }
        if (key is >= KeyCode.Mouse0 and <= KeyCode.Mouse6) return Get("key.Mouse", code - (int)KeyCode.Mouse0 + 1);
        if (key is >= KeyCode.JoystickButton0 and <= KeyCode.Joystick8Button19)
        {
            int index = code - (int)KeyCode.JoystickButton0;
            return index < 20 ? Get("key.Joystick", index) : Get("key.JoystickNumbered", index / 20, index % 20);
        }
        return name;
    }

    internal static bool IsPreset(CustomTag tag) => BuiltInTags.Find(tag.Reference) is { } stock &&
        stock.Reference == tag.Reference && (stock.Name == tag.Name || BuiltInTags.MatchesLegacy(stock.Reference, tag.Name));

    internal string TagName(CustomTag tag) => IsPreset(tag) ? Get("tag.name." + Path.GetFileNameWithoutExtension(tag.Reference)) :
        CustomName(CustomNames.TagKey(tag), tag.Name, "tag.name.");

    private static bool HasStockScript(CustomTag tag) => IsPreset(tag) && ReferenceEquals(tag, BuiltInTags.Find(tag.Reference));

    internal string TagHint(CustomTag tag)
    {
        string name = TagName(tag);
        if (!HasStockScript(tag)) return name;
        string? hint = Lookup("tag.description." + Path.GetFileNameWithoutExtension(tag.Reference));
        return hint == null ? name : Get("tag.hint", name, hint);
    }

    internal string GroupName(RuleGroup group, List<CustomTag> tags)
    {
        if (group.Match.Count == 1 && group.Match.TryGetValue(RuleMatchField.CustomTag, out var keys) && keys.Count == 1 &&
            tags.Find(tag => tag.MatchesKey(keys[0])) is { } tag && tag.MatchesKey(group.Name))
            return TagName(tag);
        return CustomName("rule.group." + group.Name, group.Name, "tag.name.");
    }

    private string CustomName(string key, string original, string prefix)
    {
        // Player names are literals, not composite format strings.
        if (selected.TryGetValue(key, out var name) || catalogs[English].TryGetValue(key, out name)) return name;
        if (defaults.TryGetValue(key, out name) && name != original) return name;
        return original.StartsWith(prefix, StringComparison.Ordinal) && Fallback.ContainsKey(original) ? Get(original) : original;
    }

    private static Dictionary<string, string> Embedded(string language, params string[] sections)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string section in sections)
        {
            string path = $"Lang/{section}{language}.json";
            using var stream = typeof(SorterText).Assembly.GetManifestResourceStream(path)
                ?? throw new InvalidOperationException($"Missing embedded language file '{path}'.");
            using var reader = new StreamReader(stream);
            foreach (var pair in Read(reader, section, path, null)) result.Add(pair.Key, pair.Value);
        }
        return result;
    }

    private static Dictionary<string, string> Read(TextReader input, string section, string path, Action<string>? warn)
    {
        using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None };
        var json = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new JsonReaderException("Expected a single language object.");
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in json.Properties())
        {
            string key = property.Name;
            string target = key.StartsWith("rule.", StringComparison.Ordinal) ? "rules/" :
                key.StartsWith("tag.", StringComparison.Ordinal) ? "tags/" : "";
            if (section == target && property.Value is JValue { Value: string text } && !string.IsNullOrWhiteSpace(text))
                entries.Add(key, text);
            else warn?.Invoke($"Ignoring invalid or misplaced language key '{key}' in '{path}'.");
        }
        return entries;
    }
}
