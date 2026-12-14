using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace InventoryRuleSorter;

internal static class BuiltInTags
{
    internal const string Material = "tag.name.material";
    internal const string Tool = "tag.name.tool";
    internal const string Equipment = "tag.name.equipment";
    internal const string Container = "tag.name.container";
    internal const string LiquidContainer = "tag.name.liquid-container";
    internal const string Fallback = "tag.name.fallback";
    internal const string Vanilla = "tag.name.vanilla";
    internal const string Other = "tag.name.other";
    internal const string Visual = "tag.name.visual-similarity";
    internal const string LegacyVisual = "视觉同类相邻";
    internal const string ScriptPrefix = "./rules/scripts/";
    internal const string CandidatePrefix = "./rule-candidates/scripts/";
    internal const string LegacyPrefix = "./scripts/";
    internal const string MaterialPath = ScriptPrefix + "material.js";
    internal const string ToolPath = ScriptPrefix + "tool.js";
    internal const string EquipmentPath = ScriptPrefix + "equipment.js";
    internal const string ContainerPath = ScriptPrefix + "container.js";
    internal const string LiquidContainerPath = ScriptPrefix + "liquid-container.js";
    internal const string FallbackPath = ScriptPrefix + "fallback.js";
    internal const string VanillaPath = ScriptPrefix + "vanilla.js";
    internal const string OtherPath = ScriptPrefix + "other.js";
    internal const string VisualPath = ScriptPrefix + "visual-similarity.js";

    // Only the original, embedded names can be aliases in old scripts. Loose translations
    // must never change the identity of a tag or the result of a membership query.
    private static readonly Dictionary<string, string> LegacyNames = ReadLegacyNames();

    private static Dictionary<string, string> ReadLegacyNames()
    {
        using var reader = new StreamReader(typeof(BuiltInTags).Assembly.GetManifestResourceStream("Lang/tags/zh_cn.json")!);
        return JObject.Parse(reader.ReadToEnd()).Properties().Where(p => p.Name.StartsWith("tag.name.", StringComparison.Ordinal))
            .ToDictionary(p => ScriptPrefix + p.Name.Substring("tag.name.".Length) + ".js", p => (string)p.Value!, StringComparer.OrdinalIgnoreCase);
    }

    internal static bool MatchesLegacy(string path, string name) =>
        LegacyNames.TryGetValue(path, out var legacy) && (legacy == name || path == VisualPath && name == LegacyVisual);

    internal static string LegacyName(CustomTag stock) => LegacyNames[stock.Reference];

    internal static IReadOnlyList<CustomTag> Definitions { get; } = Array.AsReadOnly(new[]
    {
        Define(Material, MaterialPath), Define(Tool, ToolPath),
        Define(Equipment, EquipmentPath), Define(Container, ContainerPath),
        Define(LiquidContainer, LiquidContainerPath), Define(Fallback, FallbackPath),
        Define(Vanilla, VanillaPath), Define(Other, OtherPath), Define(Visual, VisualPath),
    });

    // Standalone rule files and third-party profiles may not ship loose tag definitions.
    private static CustomTag Define(string name, string path)
    {
        string resource = "InventoryRuleSorter.Tags." + Path.GetFileName(path);
        using var reader = new StreamReader(typeof(BuiltInTags).Assembly.GetManifestResourceStream(resource)!);
        string script = reader.ReadToEnd();
        return name == Visual ? CustomTag.Visual(name, script, path)
            : new CustomTag(name, Array.Empty<string>(), DynamicTagCondition.FromJavaScript(script), path);
    }

    internal static CustomTag? Find(string key) => Definitions.FirstOrDefault(tag => tag.MatchesKey(key));

    // Only the three pre-path tags and old visual name implied an override. Later
    // labels can belong to unrelated player files with the same name.
    internal static string? LegacyPath(string name) => name switch
    {
        _ when name.StartsWith(CandidatePrefix, StringComparison.OrdinalIgnoreCase) => ScriptPrefix + name.Substring(CandidatePrefix.Length),
        _ when name.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase) => ScriptPrefix + name.Substring(LegacyPrefix.Length),
        Material => MaterialPath, Tool => ToolPath, Equipment => EquipmentPath,
        Visual or LegacyVisual => VisualPath,
        _ when name == LegacyNames[MaterialPath] => MaterialPath,
        _ when name == LegacyNames[ToolPath] => ToolPath,
        _ when name == LegacyNames[EquipmentPath] => EquipmentPath,
        _ => null
    };
}
