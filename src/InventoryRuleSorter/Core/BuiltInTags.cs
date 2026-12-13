using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace InventoryRuleSorter;

internal static class BuiltInTags
{
    internal const string Material = "材料";
    internal const string Tool = "工具";
    internal const string Equipment = "装备";
    internal const string Visual = "视觉同类相邻";

    internal static IReadOnlyList<CustomTag> Definitions { get; } = Array.AsReadOnly(new[]
    {
        Define(Material, """
            function matches(item) {
                return item.tags.some(tag => tag.trim().toLowerCase() === 'material');
            }
            """),
        Define(Tool, """
            function matches(item) {
                if (item.isVanilla && item.id.toLowerCase() === 'minifleshrebuilder') return false;
                const tags = item.tags.map(tag => tag.trim().toLowerCase());
                return !tags.includes('material') && (item.category.trim().toLowerCase() === 'tool' || tags.includes('tool'));
            }
            """),
        Define(Equipment, """
            function matches(item) {
                return item.equipmentSlot.trim().length > 0;
            }
            """),
        VisualDefault(),
    });

    // Standalone rule files and third-party profiles may not have a default-tags directory.
    private static CustomTag VisualDefault()
    {
        using var reader = new StreamReader(typeof(BuiltInTags).Assembly.GetManifestResourceStream("InventoryRuleSorter.VisualTag.js")!);
        return CustomTag.Visual(Visual, reader.ReadToEnd());
    }

    internal static CustomTag? Find(string name) => Definitions.FirstOrDefault(tag =>
        StringComparer.OrdinalIgnoreCase.Equals(tag.Name, name));

    private static CustomTag Define(string name, string script) =>
        new(name, Array.Empty<string>(), DynamicTagCondition.FromJavaScript(script));
}
