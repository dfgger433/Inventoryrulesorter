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
    internal const string DefaultId = "default";
    private readonly string assetNamespace;
    private readonly Pack baseline, active;
    internal bool Dark => active.Dark;

    internal static MaterialScreen Editor(string root, string id, Action<string>? warn) =>
        new(root, id, "inventoryrulesorter", "screens/editors/rule_editor.json", warn);

    internal static MaterialScreen Container(string root, string id, Action<string>? warn) =>
        new(root, id, "inventorycontainersorter", "screens/containers/container.json", warn);

    internal sealed class Style(string id, string fallback, Dictionary<string, string> labels)
    {
        internal string Id { get; } = id;
        internal string Name(string language) => labels.TryGetValue(language, out var label) ? label : fallback;
    }

    internal static List<Style> Discover(string root, Action<string>? warn)
    {
        var styles = new List<Style> { new(DefaultId, DefaultId, new()) };
        try
        {
            if (!Directory.Exists(root)) return styles;
            var folders = Directory.GetDirectories(root);
            Array.Sort(folders, StringComparer.Ordinal);
            foreach (string folder in folders)
            {
                string id = Path.GetFileName(folder);
                if (!PackId.IsMatch(id)) continue;
                try
                {
                    var name = ReadManifest(folder)["name"]!;
                    var labels = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (name is JObject names)
                        foreach (var property in names.Properties())
                            if (Label(property.Value) is { } label) labels[SorterText.Normalize(property.Name)] = label;
                    var style = new Style(id, labels.TryGetValue("en_us", out var english) ? english : Label(name) ?? id, labels);
                    if (id == DefaultId) styles[0] = style;
                    else styles.Add(style);
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
                {
                    warn?.Invoke($"Skipping UI style '{id}': {error.Message}");
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            warn?.Invoke($"Could not list UI styles: {error.Message}");
        }
        return styles;

        static string? Label(JToken? token) => token?.Type == JTokenType.String && token.ToString().Trim() is { Length: > 0 } value ? value : null;
    }

    private static JObject ReadManifest(string directory)
    {
        var manifest = JObject.Parse(File.ReadAllText(Path.Combine(directory, "pack.json")));
        if (manifest["name"]?.Type is not (JTokenType.String or JTokenType.Object))
            throw new InvalidDataException("pack.json must contain a name.");
        return manifest;
    }

    private MaterialScreen(string root, string id, string assetNamespace, string screenPath, Action<string>? warn)
    {
        this.assetNamespace = assetNamespace;
        baseline = ReadPack(DefaultId) ?? new Pack(false, Path.Combine(root, DefaultId, "assets", assetNamespace), new JObject());
        active = id == DefaultId || !PackId.IsMatch(id ?? string.Empty) ? baseline : ReadPack(id!) ?? baseline;

        Pack? ReadPack(string packId)
        {
            string directory = Path.Combine(root, packId);
            try
            {
                var manifest = ReadManifest(directory);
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
        var own = active.Images[key] as JObject;
        if (Resolve(active, own ?? defaults, inherited: own == null) is { } selected) yield return selected;
        if (active != baseline && Resolve(baseline, defaults) is { } fallback) yield return fallback;
    }

    private Image? Resolve(Pack pack, JObject? definition, bool inherited = false)
    {
        if (definition?["texture"] is not JValue source || source.Type != JTokenType.String ||
            source.Value is not string texture || !texture.StartsWith(assetNamespace + ":", StringComparison.Ordinal) ||
            definition["srcRect"] is not JArray rect || rect.Count != 4 || !TryInt(rect[0], out int x) ||
            !TryInt(rect[1], out int y) || !TryInt(rect[2], out int w) || !TryInt(rect[3], out int h)) return null;
        string path = texture.Substring(assetNamespace.Length + 1);
        if (!TexturePath.IsMatch(path)) return null;
        int border = 0;
        if (definition.TryGetValue("border", out JToken? value) && !TryInt(value, out border)) return null;
        int borderY = border;
        if (definition.TryGetValue("borderY", out value) && !TryInt(value, out borderY)) return null;
        if (x < 0 || y < 0 || w <= 0 || h <= 0 || border < 0 || borderY < 0 ||
            (long)border * 2 >= Math.Min(w, h) || (long)borderY * 2 >= h) return null;
        bool dark = definition["dark"]?.Type == JTokenType.Boolean ? (bool)definition["dark"]! : pack.Dark;
        // Older PNG-only overrides contain full-color icons rather than tintable white masks.
        bool mask = !inherited && definition["mask"]?.Type == JTokenType.Boolean && (bool)definition["mask"]!;
        return new Image(Path.Combine(pack.Assets, path), x, y, w, h, border, borderY, dark, mask);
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

    internal sealed class Image(string path, int x, int y, int width, int height, int border, int borderY, bool dark, bool mask)
    {
        internal string Path { get; } = path;
        internal int X { get; } = x;
        internal int Y { get; } = y;
        internal int Width { get; } = width;
        internal int Height { get; } = height;
        internal int Border { get; } = border;
        internal int BorderY { get; } = borderY;
        internal bool Dark { get; } = dark;
        internal bool Mask { get; } = mask;
        internal bool Fits(int width, int height) => X <= width - Width && Y <= height - Height;
    }
}
