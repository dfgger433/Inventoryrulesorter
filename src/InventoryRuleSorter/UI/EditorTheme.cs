#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed class EditorTheme : IDisposable
{
    private static readonly string[] Keys =
    {
        "panel", "header", "well", "button", "buttonHover", "buttonPressed", "buttonDisabled", "selected", "primary", "sortIcon",
        "toggleOff", "toggleOffHover", "toggleOn", "toggleOnHover", "input", "inputFocused", "closeIcon", "arrowDown", "arrowUp"
    };
    private readonly string root;
    private readonly Action<string>? warn;
    private readonly Dictionary<string, Slice> images = new Dictionary<string, Slice>(StringComparer.Ordinal);
    private Font? chineseFont;
    private bool triedChineseFont;
    private readonly (byte[]? Settings, byte[]? Sort) localIcons;
    internal List<MaterialScreen.Style> Styles { get; }
    internal MaterialScreen.Style CurrentStyle { get; private set; } = null!;
    internal string SelectedPack => CurrentStyle.Id;
    private bool initialized;
    private bool styleChinese;
    private bool dark;
    private GUIStyle caption = GUIStyle.none;
    private int pressedId;
    private bool outsideList;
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
    private static Color Foreground(bool isDark) => isDark ? new Color32(248, 246, 255, 255) : new Color32(34, 30, 49, 255);
    private static Color Secondary(bool isDark) => isDark ? new Color32(207, 206, 224, 255) : new Color32(61, 56, 81, 255);
    private bool IsDarkSurface(string key) => images.TryGetValue(key, out Slice? slice) ? slice.Dark : dark;

    internal EditorTheme(string pluginDirectory, Action<string>? warn, string iconJar = "")
    {
        this.warn = warn;
        root = Path.Combine(pluginDirectory, "resourcepacks");
        Styles = MaterialScreen.Discover(root, warn);
        localIcons = BogoIcons.Read(iconJar, warn);
    }

    internal void Select(string id)
    {
        var choice = Styles.Find(item => item.Id == id) ?? Styles[0];
        if (CurrentStyle == choice) return;
        ReleaseImages();
        CurrentStyle = choice;
        id = choice.Id;
        initialized = false;

        var screen = MaterialScreen.Editor(root, id, warn);
        dark = screen.Dark;
        using var atlases = new AtlasCache(warn);
        bool bundled = id is MaterialScreen.DefaultId or "modernity_dark";
        foreach (string key in Keys)
        {
            Slice? slice = key == "sortIcon" && bundled ? atlases.Icon(localIcons.Settings) : null;
            slice ??= LoadSlice(screen, key, atlases);
            if (slice != null) images.Add(key, slice);
        }
        var sort = bundled ? atlases.Icon(localIcons.Sort) : null;
        sort ??= LoadSlice(MaterialScreen.Container(root, id, warn), "sortIcon", atlases);
        if (sort == null)
        {
            using var stream = typeof(EditorTheme).Assembly.GetManifestResourceStream("InventoryRuleSorter.Sort.png");
            using var data = new MemoryStream();
            stream?.CopyTo(data);
            if (data.Length > 0) sort = atlases.Icon(data.ToArray());
        }
        if (sort != null) images.Add("containerIcon", sort);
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
        caption = Label(font, 13, FontStyle.Normal, Color.white);
        caption.alignment = TextAnchor.MiddleCenter;
        caption.contentOffset = Vector2.zero;
    }

    internal void CancelPress()
    {
        if (pressedId != 0 && GUIUtility.hotControl == pressedId) GUIUtility.hotControl = 0;
        pressedId = 0;
    }

    // Capture the pointer in parent coordinates before Unity translates it into scrolled content.
    internal Vector2 BeginList(Rect view, Vector2 scroll, Rect content)
    {
        outsideList = !view.Contains(Event.current.mousePosition);
        return GUI.BeginScrollView(view, scroll, content, false, content.height > view.height);
    }

    internal void EndList()
    {
        outsideList = false;
        GUI.EndScrollView();
    }

    private bool Handle(Rect rect, bool enabled, out ButtonPhase phase, string? tooltip = null)
    {
        var evt = Event.current;
        int id = GUIUtility.GetControlID("InventoryRuleSorter.Button".GetHashCode(), FocusType.Passive, rect);
        bool captured = pressedId == id && GUIUtility.hotControl == id;
        bool inside = !outsideList && rect.Contains(evt.mousePosition);
        enabled &= GUI.enabled;
        phase = ButtonVisual.Resolve(enabled, inside, captured);
        switch (evt.GetTypeForControl(id))
        {
            case EventType.MouseDown when evt.button == 0 && enabled && inside && GUIUtility.hotControl == 0:
                GUIUtility.hotControl = pressedId = id;
                evt.Use();
                break;
            case EventType.MouseDrag when captured:
                evt.Use();
                break;
            case EventType.MouseUp when evt.button == 0 && captured:
                CancelPress();
                evt.Use();
                return enabled && inside;
            case EventType.Repaint when inside && !string.IsNullOrEmpty(tooltip):
                GUI.tooltip = tooltip;
                break;
        }
        return false;
    }

    internal bool Toggle(Rect rect, bool on, string label)
    {
        bool clicked = Handle(rect, true, out var phase);
        if (Event.current.type != EventType.Repaint) return clicked;
        bool hover = phase is ButtonPhase.Hover or ButtonPhase.Pressed;
        string key = on ? (hover ? "toggleOnHover" : "toggleOn") : (hover ? "toggleOffHover" : "toggleOff");
        if (images.TryGetValue(key, out Slice? image))
        {
            var face = ButtonVisual.Face(rect, phase);
            var content = new GUIContent(label);
            float width = Body.CalcSize(content).x + 2;
            float x = face.center.x - (54 + width) / 2;
            GUI.DrawTexture(new Rect(x, face.center.y - 12, 44, 24), image.Texture, ScaleMode.ScaleToFit);
            GUI.Label(new Rect(x + 54, face.y, width, face.height), content, Body);
        }
        else Paint(rect, phase, label, selected: on);
        return clicked;
    }

    internal bool Click(Rect rect, string text, bool selected = false, bool primary = false, bool enabled = true, string? tooltip = null)
    {
        bool clicked = Handle(rect, enabled, out var phase, tooltip);
        Paint(rect, phase, text, selected, primary);
        return clicked;
    }

    internal bool SettingsButton(Rect rect) => IconButton(rect, "sortIcon", "Edit");
    internal bool SortButton(Rect rect, bool enabled) => IconButton(rect, "containerIcon", "Sort", enabled);
    internal bool CloseButton(Rect rect, string hint) => IconButton(rect, "closeIcon", "×", tooltip: hint);

    private bool IconButton(Rect rect, string key, string fallback, bool enabled = true, string? tooltip = null)
    {
        if (!initialized) InitializeStyles(false);
        bool clicked = Handle(rect, enabled, out var phase, tooltip);
        Paint(rect, phase, fallback, icon: key);
        return clicked;
    }

    internal bool DropDown(Rect rect, string text, bool expanded)
    {
        bool clicked = Handle(rect, true, out var phase);
        Paint(rect, phase, text, arrow: expanded ? "arrowUp" : "arrowDown");
        return clicked;
    }

    internal void PreviewIcons(Rect rect, ButtonPhase phase)
    {
        Paint(rect, phase, "Edit", icon: "sortIcon");
        rect.x += rect.width + 6;
        Paint(rect, phase, "Sort", icon: "containerIcon");
    }

    internal void SettingsIcon(Rect rect)
    {
        if (Event.current.type == EventType.Repaint && images.TryGetValue("sortIcon", out var icon))
            DrawIcon(rect, icon, Foreground(IsDarkSurface("header")), 1f);
    }

    private void Paint(Rect rect, ButtonPhase phase, string text, bool selected = false, bool primary = false,
        string? icon = null, string? arrow = null)
    {
        if (Event.current.type != EventType.Repaint) return;
        var face = ButtonVisual.Face(rect, phase);
        string key = ButtonVisual.Frame(phase, selected, primary);
        Surface(face, key, Header);
        bool darkFace = IsDarkSurface(key);
        Color ink = phase switch
        {
            ButtonPhase.Disabled => Secondary(darkFace),
            ButtonPhase.Hover when !darkFace => new Color32(37, 68, 110, 255),
            _ => Foreground(darkFace)
        };
        if (icon != null && images.TryGetValue(icon, out var sprite))
        {
            if (phase == ButtonPhase.Disabled) ink.a = .55f;
            DrawIcon(face, sprite, ink, .66f);
            return;
        }
        if (arrow != null && images.TryGetValue(arrow, out var indicator))
        {
            DrawIcon(new Rect(face.xMax - 26, face.yMin, 20, face.height), indicator, ink, .65f);
            face.xMin += 28;
            face.xMax -= 28;
        }
        caption.normal.textColor = ink;
        caption.Draw(face, new GUIContent(text), false, false, false, false);
    }

    private static void DrawIcon(Rect rect, Slice icon, Color ink, float fraction)
    {
        var texture = icon.Texture;
        var target = ButtonVisual.Fit(rect, texture.width, texture.height, fraction);
        Color old = GUI.color;
        try
        {
            GUI.color = icon.Mask ? ink : new Color(1, 1, 1, ink.a);
            GUI.DrawTexture(target, texture, ScaleMode.ScaleToFit);
        }
        finally { GUI.color = old; }
    }

    internal void Surface(Rect rect, string key, Color fallback)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (images.TryGetValue(key, out Slice? slice))
        {
            DrawSlice(rect, slice.Texture, slice.Border, key is "panel" or "header" or "well" ? 2 : 1);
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

    private static void DrawSlice(Rect target, Texture2D texture, int border, int scale)
    {
        if (border == 0)
        {
            GUI.DrawTexture(target, texture);
            return;
        }
        var aligned = GUIUtility.AlignRectToDevice(target, out int w, out int h);
        if (w <= 0 || h <= 0 || aligned.width <= 0 || aligned.height <= 0) return;
        float dx = aligned.width / w, dy = aligned.height / h;
        int ex = ButtonVisual.Edge(w, Math.Max(border, border * scale / dx));
        int ey = ButtonVisual.Edge(h, Math.Max(border, border * scale / dy));
        Span<float> xs = stackalloc float[] { aligned.xMin, aligned.xMin + dx * ex, aligned.xMax - dx * ex, aligned.xMax };
        Span<float> ys = stackalloc float[] { aligned.yMin, aligned.yMin + dy * ey, aligned.yMax - dy * ey, aligned.yMax };
        float u = (float)border / texture.width, v = (float)border / texture.height;
        Span<float> us = stackalloc float[] { 0, u, 1 - u, 1 };
        Span<float> vs = stackalloc float[] { 1, 1 - v, v, 0 };
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                var dest = Rect.MinMaxRect(xs[col], ys[row], xs[col + 1], ys[row + 1]);
                if (dest.width <= 0 || dest.height <= 0) continue;
                var uv = Rect.MinMaxRect(us[col], vs[row + 1], us[col + 1], vs[row]);
                GUI.DrawTextureWithTexCoords(dest, texture, uv);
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
        SetState(style.normal, "input");
        SetState(style.hover, "input");
        SetState(style.active, focused);
        SetState(style.focused, focused);
        return style;

        void SetState(GUIStyleState state, string key)
        {
            var slice = images[key];
            state.background = multiline ? null : slice.Texture;
            state.textColor = Foreground(slice.Dark);
        }
    }

    private static Slice? LoadSlice(MaterialScreen screen, string key, AtlasCache atlases)
    {
        foreach (var image in screen.Sources(key))
        {
            Texture2D? source = atlases.Get(image.Path);
            if (!source || !image.Fits(source!.width, source.height)) continue;
            var pixels = source.GetPixels(image.X, source.height - image.Y - image.Height, image.Width, image.Height);
            if (image.Border == 0 && !Array.Exists(pixels, pixel => pixel.a > 0)) continue;
            Texture2D target = MakeTexture(image.Width, image.Height);
            target.SetPixels(pixels);
            target.Apply(false, true);
            return new Slice(target, image.Border, image.Dark, image.Mask);
        }
        return null;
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

    private sealed class Slice(Texture2D texture, int border, bool dark, bool mask = false)
    {
        internal Texture2D Texture { get; } = texture;
        internal int Border { get; } = border;
        internal bool Dark { get; } = dark;
        internal bool Mask { get; } = mask;
    }

    private sealed class AtlasCache : IDisposable
    {
        private readonly Action<string>? warn;
        private readonly Dictionary<string, Texture2D?> cache = new Dictionary<string, Texture2D?>(StringComparer.Ordinal);
        internal AtlasCache(Action<string>? warn) => this.warn = warn;

        internal Slice? Icon(byte[]? data)
        {
            if (data == null) return null;
            var source = Decode(data, "button icon", 256);
            if (!source) return null;
            try
            {
                int w = source!.width, h = source.height;
                var pixels = source.GetPixels32();
                int left = w, right = -1, bottom = h, top = -1;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].a == 0) continue;
                    left = Math.Min(left, i % w);
                    right = Math.Max(right, i % w);
                    bottom = Math.Min(bottom, i / w);
                    top = Math.Max(top, i / w);
                }
                if (right < left) return null;
                var target = MakeTexture(right - left + 1, top - bottom + 1);
                target.SetPixels(source.GetPixels(left, bottom, target.width, target.height));
                target.Apply(false, true);
                return new Slice(target, 0, false, mask: true);
            }
            finally { UnityEngine.Object.Destroy(source); }
        }

        internal Texture2D? Get(string path)
        {
            if (cache.TryGetValue(path, out Texture2D? texture)) return texture;
            if (File.Exists(path))
            {
                try
                {
                    var file = new FileInfo(path);
                    if (file.Length > 4 * 1024 * 1024) throw new InvalidDataException("Texture exceeds 4 MiB.");
                    texture = Decode(File.ReadAllBytes(path), path, 2048);
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or UnityException)
                {
                    warn?.Invoke($"Could not load texture '{path}': {error.Message}");
                }
            }
            cache[path] = texture;
            return texture;
        }

        private Texture2D? Decode(byte[] data, string name, int limit)
        {
            Texture2D? texture = null;
            try
            {
                if (data.Length < 24 || data[0] != 0x89 || data[1] != (byte)'P' || data[2] != (byte)'N' || data[3] != (byte)'G' ||
                    PngDimension(data, 16) <= 0 || PngDimension(data, 16) > limit ||
                    PngDimension(data, 20) <= 0 || PngDimension(data, 20) > limit)
                    throw new InvalidDataException($"Expected a PNG with both dimensions at most {limit} pixels.");
                texture = MakeTexture(2, 2);
                if (!ImageConversion.LoadImage(texture, data)) throw new InvalidDataException("Could not decode the PNG.");
                return texture;
            }
            catch (Exception error) when (error is InvalidDataException or UnityException or ArgumentException)
            {
                if (texture) UnityEngine.Object.Destroy(texture);
                warn?.Invoke($"Could not decode '{name}': {error.Message}");
                return null;
            }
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
