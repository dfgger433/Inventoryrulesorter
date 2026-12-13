#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed class EditorTheme : IDisposable
{
    private const string AssetNamespace = "inventoryrulesorter";
    private const string ScreenPath = "screens/editors/rule_editor.json";
    private static readonly Regex PackId = new Regex(@"\A[a-z0-9][a-z0-9_-]{0,47}\z", RegexOptions.CultureInvariant);
    private static readonly Regex TexturePath = new Regex(@"\Ainventoryrulesorter:textures/gui/(?:[a-z0-9_-]+/)*[a-z0-9_-]+\.png\z", RegexOptions.CultureInvariant);
    private static readonly string[] Keys =
    {
        "panel", "header", "well", "button", "buttonHover", "buttonPressed", "buttonDisabled", "selected", "primary", "sortIcon",
        "toggleOff", "toggleOffHover", "toggleOn", "toggleOnHover", "input", "inputFocused"
    };
    private readonly string root;
    private readonly Action<string>? warn;
    private readonly Dictionary<string, Slice> images = new Dictionary<string, Slice>(StringComparer.Ordinal);
    private Font? chineseFont;
    private bool triedChineseFont;
    private string? selectedPack;
    private bool initialized;
    private bool styleChinese;
    private bool dark;
    private GUIStyle button = GUIStyle.none;
    private GUIStyle selectedButton = GUIStyle.none;
    private GUIStyle primaryButton = GUIStyle.none;
    private GUIStyle disabledButton = GUIStyle.none;
    internal GUIStyle Title { get; private set; } = GUIStyle.none;
    internal GUIStyle Heading { get; private set; } = GUIStyle.none;
    internal GUIStyle Body { get; private set; } = GUIStyle.none;
    internal GUIStyle Hint { get; private set; } = GUIStyle.none;
    internal GUIStyle FooterHint { get; private set; } = GUIStyle.none;
    internal GUIStyle Error { get; private set; } = GUIStyle.none;
    internal GUIStyle TextField { get; private set; } = GUIStyle.none;
    internal GUIStyle TextArea { get; private set; } = GUIStyle.none;
    internal Color Panel => dark ? new Color32(66, 67, 75, 255) : new Color32(203, 204, 212, 255);
    internal Color Header => dark ? new Color32(55, 56, 70, 255) : new Color32(227, 229, 239, 255);
    internal Color Well => dark ? new Color32(45, 47, 60, 255) : new Color32(183, 185, 201, 255);
    internal Color Edge => dark ? new Color32(124, 125, 152, 255) : new Color32(114, 114, 138, 255);
    internal Color Accent => dark ? new Color32(204, 187, 248, 255) : new Color32(83, 62, 131, 255);
    private static Color Foreground(bool isDark) => isDark ? new Color32(248, 246, 255, 255) : new Color32(34, 30, 49, 255);
    private static Color Secondary(bool isDark) => isDark ? new Color32(207, 206, 224, 255) : new Color32(61, 56, 81, 255);
    private bool IsDarkSurface(string key) => images.TryGetValue(key, out Slice? slice) ? slice.Dark : dark;

    internal EditorTheme(string pluginDirectory, Action<string>? warn)
    {
        this.warn = warn;
        root = Path.Combine(pluginDirectory, "resourcepacks");
    }

    internal void Select(string id)
    {
        string requested = PackId.IsMatch(id ?? string.Empty) ? id! : "default";
        if (selectedPack == requested) return;
        ReleaseImages();
        selectedPack = requested;
        initialized = false;

        Pack baseline = ReadPack("default") ?? new Pack(false, Path.Combine(root, "default"), new JObject());
        Pack active = requested == "default" ? baseline : ReadPack(requested) ?? baseline;
        dark = active.Dark;
        using var atlases = new AtlasCache(warn);
        foreach (string key in Keys)
        {
            JObject? defaults = baseline.Images[key] as JObject;
            JObject? definition = active.Images[key] as JObject ?? defaults;
            Slice? slice = LoadSlice(active, definition, atlases);
            if (slice == null && active != baseline) slice = LoadSlice(baseline, defaults, atlases);
            if (slice != null) images.Add(key, slice);
        }
    }

    internal void InitializeStyles(bool chinese)
    {
        if (initialized && styleChinese == chinese) return;
        initialized = true;
        styleChinese = chinese;
        if (chinese && !triedChineseFont)
        {
            triedChineseFont = true;
            try { chineseFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Noto Sans CJK SC", "SimHei", "WenQuanYi Zen Hei" }, 16); }
            catch (Exception exception) { warn?.Invoke($"Could not create a Chinese font for the sort editor: {exception.Message}"); }
        }

        Font font = chinese && chineseFont ? chineseFont! : GUI.skin.font;
        bool headerDark = IsDarkSurface("header");
        bool wellDark = IsDarkSurface("well");
        Title = Label(font, 23, FontStyle.Bold, Foreground(headerDark));
        Heading = Label(font, 16, FontStyle.Bold, Foreground(wellDark));
        Body = Label(font, 14, FontStyle.Normal, Foreground(wellDark));
        Hint = Label(font, 13, FontStyle.Normal, Secondary(wellDark), true);
        FooterHint = Label(font, 13, FontStyle.Normal, Secondary(IsDarkSurface("panel")), true);
        Error = Label(font, 13, FontStyle.Bold, IsDarkSurface("panel") ? new Color32(255, 203, 203, 255) : new Color32(110, 20, 35, 255), true);
        TextField = InputStyle(font, multiline: false);
        TextArea = InputStyle(font, multiline: true);
        button = Button(font, "button", "buttonHover", "buttonPressed");
        selectedButton = Button(font, "selected", "selected", "buttonPressed");
        primaryButton = Button(font, "primary", "primary", "buttonPressed");
        disabledButton = Button(font, "buttonDisabled", "buttonDisabled", "buttonDisabled", muted: true);
    }

    internal bool SettingsButton(Rect rect)
    {
        if (!initialized) InitializeStyles(false);
        if (!images.TryGetValue("sortIcon", out Slice? icon)) return GUI.Button(rect, "Sort", button);

        bool clicked = GUI.Button(rect, GUIContent.none, button);
        if (Event.current.type == EventType.Repaint)
        {
            float size = Mathf.Round(Mathf.Min(rect.width, rect.height) * .78f);
            var target = new Rect(Mathf.Round(rect.center.x - size / 2), Mathf.Round(rect.center.y - size / 2), size, size);
            GUI.DrawTexture(target, icon.Texture, ScaleMode.ScaleToFit);
        }
        return clicked;
    }

    internal bool Toggle(Rect rect, bool on, string label)
    {
        bool hover = rect.Contains(Event.current.mousePosition);
        string key = on ? (hover ? "toggleOnHover" : "toggleOn") : (hover ? "toggleOffHover" : "toggleOff");
        if (!images.TryGetValue(key, out Slice? image)) return Click(rect, label, selected: on);

        bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
        if (Event.current.type == EventType.Repaint)
        {
            float x = rect.center.x - 52;
            GUI.DrawTexture(new Rect(x, rect.center.y - 12, 44, 24), image.Texture, ScaleMode.ScaleToFit);
            GUI.Label(new Rect(x + 54, rect.y, 80, rect.height), label, Body);
        }
        return clicked;
    }

    internal bool Click(Rect rect, string text, bool selected = false, bool primary = false, bool enabled = true, string? tooltip = null)
    {
        bool previous = GUI.enabled;
        GUI.enabled = previous && enabled;
        try
        {
            GUIStyle style = !enabled ? disabledButton : primary ? primaryButton : selected ? selectedButton : button;
            return GUI.Button(rect, new GUIContent(text, tooltip), style);
        }
        finally { GUI.enabled = previous; }
    }

    internal void Surface(Rect rect, string key, Color fallback)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (images.TryGetValue(key, out Slice? slice))
        {
            DrawSlice(rect, slice.Texture, slice.Border);
            return;
        }
        if (key == "sortIcon")
        {
            Fill(new Rect(rect.x + 4, rect.y + 5, 21, 3), fallback);
            Fill(new Rect(rect.x + 4, rect.y + 12, 16, 3), fallback);
            Fill(new Rect(rect.x + 4, rect.y + 19, 10, 3), fallback);
            return;
        }
        Fill(rect, Edge);
        Fill(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), fallback);
    }

    internal static void Fill(Rect rect, Color color)
    {
        if (Event.current.type != EventType.Repaint) return;
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static void DrawSlice(Rect target, Texture2D texture, int border)
    {
        if (border == 0)
        {
            GUI.DrawTexture(target, texture);
            return;
        }
        float edge = Mathf.Min(border * 2f, target.width / 2f, target.height / 2f);
        for (int row = 0; row < 3; row++)
        {
            float y = row == 0 ? 0 : row == 1 ? edge : target.height - edge;
            float height = row == 1 ? target.height - 2 * edge : edge;
            float v = row == 0 ? 1f - (float)border / texture.height : row == 1 ? (float)border / texture.height : 0;
            float dv = row == 1 ? 1f - 2f * border / texture.height : (float)border / texture.height;
            for (int col = 0; col < 3; col++)
            {
                float x = col == 0 ? 0 : col == 1 ? edge : target.width - edge;
                float width = col == 1 ? target.width - 2 * edge : edge;
                float u = col == 0 ? 0 : col == 1 ? (float)border / texture.width : 1f - (float)border / texture.width;
                float du = col == 1 ? 1f - 2f * border / texture.width : (float)border / texture.width;
                GUI.DrawTextureWithTexCoords(new Rect(target.x + x, target.y + y, width, height), texture, new Rect(u, v, du, dv));
            }
        }
    }

    private static GUIStyle Label(Font font, int size, FontStyle weight, Color color, bool wrap = false)
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            font = font,
            fontSize = size,
            fontStyle = weight,
            alignment = TextAnchor.MiddleLeft,
            wordWrap = wrap,
            clipping = TextClipping.Clip,
            richText = false,
            padding = new RectOffset(0, 0, 0, 0)
        };
        style.normal.textColor = color;
        return style;
    }

    private GUIStyle InputStyle(Font font, bool multiline)
    {
        var style = new GUIStyle(multiline ? GUI.skin.textArea : GUI.skin.textField)
        {
            font = font, fontSize = 14, wordWrap = multiline, richText = false
        };
        if (!images.TryGetValue("input", out Slice? basis)) return style;

        int edge = basis.Border;
        style.border = new RectOffset(edge, edge, edge, edge);
        style.padding = new RectOffset(6, 6, 4, 3);
        style.alignment = multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
        string focused = images.ContainsKey("inputFocused") ? "inputFocused" : "input";
        SetState(style.normal, "input", false);
        SetState(style.hover, "input", false);
        SetState(style.active, focused, false);
        SetState(style.focused, focused, false);
        return style;
    }

    private GUIStyle Button(Font font, string normal, string hover, string active, bool muted = false)
    {
        var style = new GUIStyle(GUI.skin.button)
        {
            font = font,
            fontSize = 13,
            fixedWidth = 0,
            fixedHeight = 0,
            alignment = TextAnchor.MiddleCenter,
            clipping = TextClipping.Clip,
            richText = false,
            padding = new RectOffset(2, 2, 0, 0)
        };
        if (images.TryGetValue(normal, out Slice? basis))
            style.border = new RectOffset(basis.Border, basis.Border, basis.Border, basis.Border);
        SetState(style.normal, normal, muted);
        SetState(style.hover, hover, muted);
        SetState(style.active, active, muted);
        SetState(style.focused, hover, muted);
        return style;
    }

    private void SetState(GUIStyleState state, string key, bool muted)
    {
        if (images.TryGetValue(key, out Slice? slice))
        {
            state.background = slice.Texture;
        }
        state.textColor = slice == null ? Color.white : muted ? Secondary(slice.Dark) : Foreground(slice.Dark);
    }

    private Pack? ReadPack(string id)
    {
        string directory = Path.Combine(root, id);
        try
        {
            var manifest = JObject.Parse(File.ReadAllText(Path.Combine(directory, "pack.json")));
            JToken? name = manifest["name"];
            if (name?.Type != JTokenType.String && name?.Type != JTokenType.Object)
                throw new InvalidDataException("pack.json must contain a name.");
            string path = Path.Combine(directory, "assets", AssetNamespace, ScreenPath);
            var definitions = File.Exists(path) ? JObject.Parse(File.ReadAllText(path))["images"] as JObject : null;
            return new Pack(manifest["dark"]?.Type == JTokenType.Boolean && (bool)manifest["dark"]!, directory, definitions ?? new JObject());
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is JsonException)
        {
            warn?.Invoke($"Could not read sort editor material pack '{id}': {error.Message}");
            return null;
        }
    }

    private static Slice? LoadSlice(Pack pack, JObject? definition, AtlasCache atlases)
    {
        if (definition?["texture"] is not JValue source || source.Type != JTokenType.String ||
            source.Value is not string texturePath || !TexturePath.IsMatch(texturePath) ||
            definition["srcRect"] is not JArray rect || rect.Count != 4 || !TryInt(rect[0], out int x) ||
            !TryInt(rect[1], out int y) || !TryInt(rect[2], out int w) || !TryInt(rect[3], out int h)) return null;
        int border = 0;
        if (definition.TryGetValue("border", out JToken? value) && !TryInt(value, out border)) return null;
        if (x < 0 || y < 0 || w <= 0 || h <= 0 || border < 0 || (long)border * 2 >= Math.Min(w, h)) return null;
        string path = Path.Combine(pack.Directory, "assets", AssetNamespace, texturePath.Substring(AssetNamespace.Length + 1));
        Texture2D? sourceTexture = atlases.Get(path);
        if (!sourceTexture || x > sourceTexture!.width - w || y > sourceTexture.height - h) return null;
        Texture2D target = MakeTexture(w, h);
        target.SetPixels(sourceTexture.GetPixels(x, sourceTexture.height - y - h, w, h));
        target.Apply(false, true);
        // The blue highlight is a light surface even in Modernity Dark.
        bool dark = definition["dark"]?.Type == JTokenType.Boolean ? (bool)definition["dark"]! : pack.Dark;
        return new Slice(target, border, dark);
    }

    private static bool TryInt(JToken token, out int value)
    {
        value = 0;
        return token.Type == JTokenType.Integer && int.TryParse(token.ToString(Formatting.None), out value);
    }

    private static Texture2D MakeTexture(int w, int h) => new Texture2D(w, h, TextureFormat.RGBA32, false)
    {
        filterMode = FilterMode.Point,
        wrapMode = TextureWrapMode.Clamp,
        hideFlags = HideFlags.HideAndDontSave
    };

    private void ReleaseImages()
    {
        foreach (Slice slice in images.Values) UnityEngine.Object.Destroy(slice.Texture);
        images.Clear();
    }

    public void Dispose()
    {
        ReleaseImages();
        if (chineseFont) UnityEngine.Object.Destroy(chineseFont);
        chineseFont = null;
    }

    private sealed class Pack(bool dark, string directory, JObject images)
    {
        internal bool Dark { get; } = dark;
        internal string Directory { get; } = directory;
        internal JObject Images { get; } = images;
    }

    private sealed class Slice(Texture2D texture, int border, bool dark)
    {
        internal Texture2D Texture { get; } = texture;
        internal int Border { get; } = border;
        internal bool Dark { get; } = dark;
    }

    private sealed class AtlasCache : IDisposable
    {
        private readonly Action<string>? warn;
        private readonly Dictionary<string, Texture2D?> cache = new Dictionary<string, Texture2D?>(StringComparer.Ordinal);
        internal AtlasCache(Action<string>? warn) => this.warn = warn;

        internal Texture2D? Get(string path)
        {
            if (cache.TryGetValue(path, out Texture2D? texture)) return texture;
            if (File.Exists(path))
            {
                try
                {
                    var file = new FileInfo(path);
                    if (file.Length > 4 * 1024 * 1024) throw new InvalidDataException("Texture exceeds 4 MiB.");
                    byte[] data = File.ReadAllBytes(path);
                    if (data.Length < 24 || data[0] != 0x89 || data[1] != (byte)'P' || data[2] != (byte)'N' || data[3] != (byte)'G' ||
                        PngDimension(data, 16) is <= 0 or > 2048 || PngDimension(data, 20) is <= 0 or > 2048)
                        throw new InvalidDataException("Expected a PNG with both dimensions at most 2048 pixels.");
                    texture = MakeTexture(2, 2);
                    if (!ImageConversion.LoadImage(texture, data)) throw new InvalidDataException("Could not decode the PNG.");
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is UnityException)
                {
                    if (texture) UnityEngine.Object.Destroy(texture);
                    texture = null;
                    warn?.Invoke($"Could not load sort editor texture '{path}': {error.Message}");
                }
            }
            cache[path] = texture;
            return texture;
        }

        private static int PngDimension(byte[] data, int offset) => data[offset] << 24 | data[offset + 1] << 16 | data[offset + 2] << 8 | data[offset + 3];

        public void Dispose()
        {
            foreach (Texture2D? texture in cache.Values)
                if (texture) UnityEngine.Object.Destroy(texture);
            cache.Clear();
        }
    }
}
