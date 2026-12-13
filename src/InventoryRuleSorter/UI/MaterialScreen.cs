using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace InventoryRuleSorter;

// Resolve screen definitions without Unity so each mod owns its image keys and texture paths.
internal sealed class MaterialScreen
{
    private static readonly Regex PackId = new(@"\A[a-z0-9][a-z0-9_-]{0,47}\z", RegexOptions.CultureInvariant);
    private static readonly Regex TexturePath = new(@"\Atextures/gui/(?:[a-z0-9_-]+/)*[a-z0-9_-]+\.png\z", RegexOptions.CultureInvariant);
    private readonly string assetNamespace;
    private readonly Pack baseline, active;
    internal bool Dark => active.Dark;

    internal static MaterialScreen Editor(string root, string id, Action<string>? warn) =>
        new(root, id, "inventoryrulesorter", "screens/editors/rule_editor.json", warn);

    internal static MaterialScreen Container(string root, string id, Action<string>? warn) =>
        new(root, id, "inventorycontainersorter", "screens/containers/container.json", warn);

    private MaterialScreen(string root, string id, string assetNamespace, string screenPath, Action<string>? warn)
    {
        this.assetNamespace = assetNamespace;
        baseline = ReadPack("default") ?? new Pack(false, Path.Combine(root, "default", "assets", assetNamespace), new JObject());
        active = id == "default" || !PackId.IsMatch(id ?? string.Empty) ? baseline : ReadPack(id!) ?? baseline;

        Pack? ReadPack(string packId)
        {
            string directory = Path.Combine(root, packId);
            try
            {
                var manifest = JObject.Parse(File.ReadAllText(Path.Combine(directory, "pack.json")));
                JToken? name = manifest["name"];
                if (name?.Type != JTokenType.String && name?.Type != JTokenType.Object)
                    throw new InvalidDataException("pack.json must contain a name.");
                string assets = Path.Combine(directory, "assets", assetNamespace);
                string path = Path.Combine(assets, screenPath);
                var images = File.Exists(path) ? JObject.Parse(File.ReadAllText(path))["images"] as JObject : null;
                return new Pack(manifest["dark"]?.Type == JTokenType.Boolean && (bool)manifest["dark"]!, assets, images ?? new JObject());
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            {
                warn?.Invoke($"Could not read {assetNamespace} material pack '{packId}': {error.Message}");
                return null;
            }
        }
    }

    // A PNG-only override inherits the default crop. A failed override retries the default pair.
    internal IEnumerable<Image> Sources(string key)
    {
        var defaults = baseline.Images[key] as JObject;
        if (Resolve(active, active.Images[key] as JObject ?? defaults) is { } selected) yield return selected;
        if (active != baseline && Resolve(baseline, defaults) is { } fallback) yield return fallback;
    }

    private Image? Resolve(Pack pack, JObject? definition)
    {
        if (definition?["texture"] is not JValue source || source.Type != JTokenType.String ||
            source.Value is not string texture || !texture.StartsWith(assetNamespace + ":", StringComparison.Ordinal) ||
            definition["srcRect"] is not JArray rect || rect.Count != 4 || !TryInt(rect[0], out int x) ||
            !TryInt(rect[1], out int y) || !TryInt(rect[2], out int w) || !TryInt(rect[3], out int h)) return null;
        string path = texture.Substring(assetNamespace.Length + 1);
        if (!TexturePath.IsMatch(path)) return null;
        int border = 0;
        if (definition.TryGetValue("border", out JToken? value) && !TryInt(value, out border)) return null;
        if (x < 0 || y < 0 || w <= 0 || h <= 0 || border < 0 || (long)border * 2 >= Math.Min(w, h)) return null;
        bool dark = definition["dark"]?.Type == JTokenType.Boolean ? (bool)definition["dark"]! : pack.Dark;
        return new Image(Path.Combine(pack.Assets, path), x, y, w, h, border, dark);
    }

    private static bool TryInt(JToken token, out int value)
    {
        value = 0;
        return token.Type == JTokenType.Integer && int.TryParse(token.ToString(Formatting.None), out value);
    }

    private sealed class Pack(bool dark, string assets, JObject images)
    {
        internal bool Dark { get; } = dark;
        internal string Assets { get; } = assets;
        internal JObject Images { get; } = images;
    }

    internal sealed class Image(string path, int x, int y, int width, int height, int border, bool dark)
    {
        internal string Path { get; } = path;
        internal int X { get; } = x;
        internal int Y { get; } = y;
        internal int Width { get; } = width;
        internal int Height { get; } = height;
        internal int Border { get; } = border;
        internal bool Dark { get; } = dark;
        internal bool Fits(int width, int height) => X <= width - Width && Y <= height - Height;
    }
}
