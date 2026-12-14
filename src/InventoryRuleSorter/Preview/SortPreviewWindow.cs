#if INCLUDE_SORT_PREVIEW
// SPDX-License-Identifier: LGPL-3.0-or-later
// Adapted from Casualties: Unknown Not Enough Items and its contributors:
// src/NotEnoughItems/UI/Screens/CatalogScreen.cs (DrawCatalog) and ItemSlot.cs (TryDrawSprite).
// The paged catalog and sprite renderer were modified for a read-only sort preview.
// See the upstream LICENSE (GNU LGPL v3) and COPYING (GNU GPL v3).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed class SortPreviewWindow
{
    private readonly Func<SortProfile, IReadOnlyList<SortPreviewEntry>> _readSortedCatalog;
    private readonly EditorTheme _theme;
    private IReadOnlyList<SortPreviewEntry> _entries = Array.Empty<SortPreviewEntry>();
    private readonly OutlinePageCache _outlines = new();
    private SortProfile? _sortedProfile;
    private readonly Action<string> _warn;
    private bool _catalogFailed;
    private bool _refreshRequested;
    private int _page;
    private int _selected = -1;
    private GUIStyle? _nameStyle;
    private GUIStyle? _detailStyle;
    private GUIStyle? _fallbackStyle;

    internal SortPreviewWindow(Func<SortProfile, IReadOnlyList<SortPreviewEntry>> readSortedCatalog, EditorTheme theme, Action<string> warn)
    {
        _readSortedCatalog = readSortedCatalog ?? throw new ArgumentNullException(nameof(readSortedCatalog));
        _theme = theme;
        _warn = warn;
    }

    internal bool IsOpen { get; private set; }

    internal void Open()
    {
        IsOpen = true;
        _refreshRequested = true;
        _page = 0;
        _selected = -1;
    }

    internal void Close()
    {
        IsOpen = false;
        _refreshRequested = false;
        _entries = Array.Empty<SortPreviewEntry>();
        _outlines.Clear();
        _sortedProfile = null;
        _catalogFailed = false;
    }

    internal void OnGUI()
    {
        if (!IsOpen) return;
        var input = Event.current;
        if (input.type == EventType.KeyDown && input.keyCode == KeyCode.Escape)
        {
            input.Use();
            Close();
            return;
        }
        if (!ReferenceEquals(_sortedProfile, InventorySortApi.CurrentProfile))
        {
            _page = 0;
            _selected = -1;
            _refreshRequested = true;
        }
        if (_refreshRequested) ReadCatalog();

        float width = Mathf.Min(790f, Screen.width - 32f);
        float height = Mathf.Min(550f, Screen.height - 32f);
        if (width < 220 || height < 185) return;
        var bounds = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
        int depth = GUI.depth;
        GUI.depth = -20;
        try
        {
            GUI.Box(bounds, GUIContent.none);
            DrawContents(bounds);
        }
        finally { GUI.depth = depth; }
    }

    private void ReadCatalog()
    {
        _refreshRequested = false;
        _sortedProfile = InventorySortApi.CurrentProfile;
        _catalogFailed = false;
        try { _entries = _readSortedCatalog(_sortedProfile) ?? Array.Empty<SortPreviewEntry>(); }
        catch (Exception error)
        {
            _entries = Array.Empty<SortPreviewEntry>();
            _catalogFailed = true;
            _warn($"Could not load the sort preview: {error}");
        }
    }

    private void DrawContents(Rect bounds)
    {
        float left = bounds.x + 12;
        float right = bounds.xMax - 12;
        float top = bounds.y + 10;
        _theme.InitializeStyles();
        NameStyle.font = DetailStyle.font = FallbackStyle.font = _theme.Body.font;
        GUI.Label(new Rect(left, top, right - left - 138, 24), _theme.Text.Get("preview.title"), NameStyle);
        if (_theme.Click(new Rect(right - 132, top, 72, 24), _theme.Text.Get("preview.refresh")))
        {
            _refreshRequested = true;
            _page = 0;
            _selected = -1;
        }
        if (_theme.CloseButton(new Rect(right - 24, top, 24, 24), _theme.Text.Get("common.close")))
        {
            Close();
            return;
        }
        var grid = Rect.MinMaxRect(left, top + 64, right, bounds.yMax - 76);
        DrawCatalog(grid);
        if (_selected >= 0 && _selected < _entries.Count)
        {
            var entry = _entries[_selected];
            string detail = entry.Id + "   |   " + _theme.Text.PreviewDetails(entry.Item);
            GUI.Label(new Rect(left, bounds.yMax - 68, grid.width, 24), $"#{_selected + 1}  {entry.Name}", NameStyle);
            GUI.Label(new Rect(left, bounds.yMax - 44, grid.width, 40), detail, DetailStyle);
        }
        else if (_entries.Count > 0)
        {
            GUI.Label(new Rect(left, bounds.yMax - 49, grid.width, 40), _theme.Text.Get("preview.hint"), DetailStyle);
        }
    }

    // Adapted from NEI's catalog: page by the visible capacity, wrap with buttons or wheel,
    // then index the supplied list in row-major order so the preview preserves the sort result.
    private void DrawCatalog(Rect grid)
    {
        const float rowHeight = 44;
        int columns = Mathf.Max(1, (int)(grid.width / 145));
        int rows = Mathf.Max(1, (int)(grid.height / rowHeight));
        int capacity = columns * rows;
        int pages = _entries.Count == 0 ? 1 : (_entries.Count - 1) / capacity + 1;
        _page = Mathf.Clamp(_page, 0, pages - 1);
        var e = Event.current;
        if (pages > 1 && e.type == EventType.ScrollWheel && grid.Contains(e.mousePosition))
        {
            _page = Wrap(_page + (e.delta.y > 0 ? 1 : -1), pages);
            e.Use();
        }
        float top = grid.y - 28;
        if (_theme.Click(new Rect(grid.x, top, 26, 24), "<", enabled: pages > 1, tooltip: _theme.Text.Get("preview.previous")))
            _page = Wrap(_page - 1, pages);
        if (_theme.Click(new Rect(grid.xMax - 26, top, 26, 24), ">", enabled: pages > 1, tooltip: _theme.Text.Get("preview.next")))
            _page = Wrap(_page + 1, pages);
        GUI.Label(new Rect(grid.x + 32, top, grid.width - 64, 24), _theme.Text.Get("preview.count", _page + 1, pages, _entries.Count), NameStyle);

        if (_entries.Count == 0)
        {
            GUI.Label(new Rect(grid.x, grid.y + 4, grid.width, Mathf.Max(40, grid.height)),
                _catalogFailed ? _theme.Text.Get("preview.error", _theme.Text.Get("preview.retry")) : _theme.Text.Get("preview.empty"), DetailStyle);
            return;
        }
        float cell = grid.width / columns;
        int start = _page * capacity;
        int count = Math.Min(capacity, _entries.Count - start);
        for (int i = 0; i < count; i++)
        {
            int index = start + i;
            var slot = new Rect(grid.x + i % columns * cell, grid.y + i / columns * rowHeight, cell - 3, rowHeight - 3);
            if (GUI.Toggle(slot, _selected == index, GUIContent.none, GUI.skin.button)) _selected = index;
            var entry = _entries[index];
            var icon = new Rect(slot.x + 5, slot.y + 5, slot.height - 10, slot.height - 10);
            if (e.type == EventType.Repaint && !TryDrawSprite(icon, entry.Icon))
                GUI.Label(icon, string.IsNullOrEmpty(entry.Name) ? "?" : entry.Name.Substring(0, 1), FallbackStyle);
            GUI.Label(new Rect(icon.xMax + 4, slot.y + 2, slot.xMax - icon.xMax - 8, slot.height - 4), entry.Name, NameStyle);
        }
        if (e.type == EventType.Repaint && SorterPlugin.ShowGroupOutlines && _sortedProfile != null)
        {
            var page = _outlines.Get(_sortedProfile, _entries, start, count, columns, entry => entry.Item);
            GroupOutlineRenderer.Draw(page, columns, new Rect(grid.x, grid.y, cell, rowHeight));
        }
    }

    private GUIStyle NameStyle => _nameStyle ??= new GUIStyle(GUI.skin.label)
    {
        clipping = TextClipping.Clip,
        alignment = TextAnchor.MiddleLeft,
        richText = false
    };

    private GUIStyle DetailStyle => _detailStyle ??= new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
    private GUIStyle FallbackStyle => _fallbackStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };

    private static int Wrap(int page, int pages) => (page + pages) % pages;

    // Adapted from NEI's rectangular sprite UV renderer. Tight or rotated atlas slots
    // fall back to a label because a rectangle cannot reproduce their source correctly.
    private static bool TryDrawSprite(Rect rect, Sprite? sprite)
    {
        if (!sprite || !sprite!.texture || sprite.packingRotation != SpritePackingRotation.None) return false;
        var texture = sprite.texture;
        Rect source;
        try { source = sprite.textureRect; }
        catch (UnityException) { return false; }
        if (source.width <= 0 || source.height <= 0) return false;
        float scale = Mathf.Min(rect.width / source.width, rect.height / source.height);
        float width = source.width * scale;
        float height = source.height * scale;
        var destination = new Rect(rect.center.x - width / 2, rect.center.y - height / 2, width, height);
        var uv = new Rect(source.x / texture.width, source.y / texture.height, source.width / texture.width, source.height / texture.height);
        GUI.DrawTextureWithTexCoords(destination, texture, uv, true);
        return true;
    }
}
#endif
