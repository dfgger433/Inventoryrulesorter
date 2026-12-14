#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace InventoryRuleSorter;

/// <summary>Edits a private working copy of the shared sorting profile.</summary>
internal sealed partial class RuleEditor : IDisposable
{
    private enum Page { Priority, CustomTags, CustomRules, Debug, Container, Style }

    private Page page;
    private readonly List<CustomTag> customTags = new();
    private IMECompositionMode? previousImeMode;
    private const float Width = 828f;
    private const float Height = 504f;
    private const float RowHeight = 34f;
    private IReadOnlyList<SortRule> candidates = Array.Empty<SortRule>();
    private static readonly StringComparer KeyComparer = StringComparer.OrdinalIgnoreCase;
    private readonly EditorTheme theme;
    private readonly Action<SortProfile> save;
    private readonly Action<string>? warn;
    private readonly Action<bool>? saveOutlines;
    private readonly Action<bool>? saveDebugLogs;
    private bool groupOutlines, initialGroupOutlines;
    private bool debugLogs, initialDebugLogs;
    private SortProfile initialProfile = SortProfile.Empty;
    private readonly List<SortRule> rules = new List<SortRule>();
    private readonly Dictionary<RuleKind, List<Choice>> catalog = new Dictionary<RuleKind, List<Choice>>();
    private Vector2 ruleScroll, valueScroll, choiceScroll;
    private int selection;
    private SorterText Text => theme.Text;
    private string T(string key, params object[] args) => Text.Get(key, args);
    private string DisplayName(SortRule rule) => Text.RuleName(rule);
    private bool showRules;
    private string? error;

    internal RuleEditor(EditorTheme theme, Action<SortProfile> save, Action<string>? warn = null,
        Action<bool>? saveOutlines = null, Action<bool>? saveDebugLogs = null, Action<string>? saveStyle = null,
        Action<string>? saveLanguage = null)
    {
        this.save = save ?? throw new ArgumentNullException(nameof(save));
        this.warn = warn;
        this.saveOutlines = saveOutlines;
        this.saveDebugLogs = saveDebugLogs;
        this.saveStyle = saveStyle;
        this.saveLanguage = saveLanguage;
        this.theme = theme ?? throw new ArgumentNullException(nameof(theme));
    }

    internal bool IsOpen { get; private set; }

    internal void Open(SortProfile profile, IReadOnlyList<SortRule> candidates, IEnumerable<ItemInfo> items,
        bool showGroupOutlines = false, bool debugLogging = false)
    {
        if (IsOpen) return;
        Text.RegisterNames(profile, candidates);
        Text.Reload(Text.Choice);
        initialLanguage = Text.Choice;
        initialStyle = theme.SelectedPack;
        menu = Menu.None;
        this.candidates = candidates;
        groupOutlines = initialGroupOutlines = showGroupOutlines;
        debugLogs = initialDebugLogs = debugLogging;
        containerDraft = ContainerOptions.Active is { } options ? new ContainerDraft(options.Reverse.Value, options.Key.Value) : null;
        initialProfile = profile;
        page = Page.Priority;
        ResetDraft(profile);
        customTags.Clear();
        customTags.AddRange(profile.CustomTags);
        ResetCustomTagsPage();
        ResetCustomRulesPage();
        SetCatalog(items);
        IsOpen = true;
    }

    internal void Close()
    {
        if (!IsOpen) return;
        theme.CancelPress();
        theme.Select(initialStyle);
        Text.Select(initialLanguage);
        if (previousImeMode.HasValue) Input.imeCompositionMode = previousImeMode.Value;
        previousImeMode = null;
        IsOpen = false;
    }

    internal void SetCatalog(IEnumerable<ItemInfo> items)
    {
        var categories = new Dictionary<string, Choice>(KeyComparer);
        var slots = new Dictionary<string, Choice>(KeyComparer);
        var mods = new Dictionary<string, Choice>(KeyComparer);
        foreach (ItemInfo item in items)
        {
            AddChoice(categories, item.Category, item.Category);
            AddChoice(slots, item.EquipmentSlot, item.EquipmentSlot);
            if (item.IsVanilla) continue;
            string modKey = string.IsNullOrWhiteSpace(item.ModId) ? item.ModName : item.ModId;
            AddChoice(mods, modKey, string.IsNullOrWhiteSpace(item.ModName) ? modKey : item.ModName);
        }
        catalog[RuleKind.Category] = OrderChoices(categories);
        catalog[RuleKind.EquipmentSlot] = OrderChoices(slots);
        catalog[RuleKind.ModName] = OrderChoices(mods);
    }

    internal void OnGUI()
    {
        if (!IsOpen) return;
        Event evt = Event.current;
        if (evt.type == EventType.ScrollWheel) theme.CancelPress();
        if (page == Page.Container && evt.type == EventType.KeyDown && containerDraft?.Capture(evt.keyCode) == true)
        {
            evt.Use();
            return;
        }
        if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape && string.IsNullOrEmpty(Input.compositionString))
        {
            theme.CancelPress();
            if (menu != Menu.None) menu = Menu.None;
            else if (page == Page.Priority && showRules) showRules = false;
            else Close();
            evt.Use();
            return;
        }

        Matrix4x4 oldMatrix = GUI.matrix;
        Color oldColor = GUI.color;
        Color oldContent = GUI.contentColor;
        Color oldBackground = GUI.backgroundColor;
        bool oldEnabled = GUI.enabled;
        int oldDepth = GUI.depth;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            GUI.depth = -1000;
            GUI.enabled = true;
            GUI.color = GUI.contentColor = GUI.backgroundColor = Color.white;
            theme.InitializeStyles();
            EditorTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.035f, 0.04f, 0.065f, 0.72f));
            float scale = Mathf.Min(1.5f, (Screen.width - 16f) / Width, (Screen.height - 16f) / Height);
            if (scale <= 0f) return;
            var origin = new Vector3(Mathf.Round((Screen.width - Width * scale) / 2f), Mathf.Round((Screen.height - Height * scale) / 2f), 0);
            GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1f));
            DrawEditor();
            if (evt.rawType == EventType.MouseUp && evt.button == 0) theme.CancelPress();
            if (evt.isMouse || evt.isKey || evt.type == EventType.ScrollWheel) evt.Use();
        }
        finally
        {
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
            GUI.contentColor = oldContent;
            GUI.backgroundColor = oldBackground;
            GUI.enabled = oldEnabled;
            GUI.depth = oldDepth;
        }
    }

    private void DrawEditor()
    {
        theme.Surface(new Rect(0, 0, Width, Height), "panel", theme.Panel);
        theme.Surface(new Rect(12, 12, Width - 24, 52), "header", theme.Header);
        theme.SettingsIcon(new Rect(24, 24, 28, 28));
        GUI.Label(new Rect(60, 20, 152, 36), T("editor.title"), theme.Title);
        DrawPageTab(Page.Priority, 212, 100, T("priority.title"));
        DrawPageTab(Page.CustomTags, 317, 100, T("tag.title"));
        DrawPageTab(Page.CustomRules, 422, 104, T("rule.title"));
        DrawPageTab(Page.Debug, 531, 66, T("debug.title"));
        if (containerDraft != null) DrawPageTab(Page.Container, 602, 90, T("container.title"));
        DrawPageTab(Page.Style, 697, 68, T("style.title"));
        if (theme.CloseButton(new Rect(772, 23, 30, 30), T("common.close"))) { Close(); return; }

        switch (page)
        {
            case Page.Style:
                DrawStylePage();
                break;
            case Page.Container:
                DrawContainerPage(containerDraft!);
                break;
            case Page.Debug:
                theme.Surface(new Rect(14, 75, 800, 371), "input", theme.Well);
                GUI.Label(new Rect(26, 94, 480, 28), T("debug.outlines"), theme.Heading);
                GUI.Label(new Rect(26, 132, 540, 64), T("debug.outlinesHint"), theme.Hint);
                if (theme.Toggle(new Rect(606, 96, 180, 32), groupOutlines, groupOutlines ? T("common.on") : T("common.off")))
                    groupOutlines = !groupOutlines;
                EditorTheme.Fill(new Rect(26, 206, 776, 1), theme.Edge);
                GUI.Label(new Rect(26, 222, 480, 28), T("debug.logging"), theme.Heading);
                GUI.Label(new Rect(26, 260, 540, 64), T("debug.loggingHint"), theme.Hint);
                if (theme.Toggle(new Rect(606, 224, 180, 32), debugLogs, debugLogs ? T("common.on") : T("common.off")))
                    debugLogs = !debugLogs;
                break;
            case Page.Priority:
                DrawRules(new Rect(14, 75, 372, 371));
                DrawDetails(new Rect(398, 75, 416, 371));
                break;
            case Page.CustomTags:
                DrawCustomTagsPage();
                break;
            case Page.CustomRules:
                DrawCustomRulesPage();
                break;
        }
        EditorTheme.Fill(new Rect(15, 456, Width - 30, 1), theme.Edge);
        if (error != null) GUI.Label(new Rect(22, 459, 530, 42), error, theme.Error);
        else if (!string.IsNullOrEmpty(GUI.tooltip))
            GUI.Label(new Rect(22, 459, 530, 42), GUI.tooltip, theme.FooterHint);
        if (theme.Click(new Rect(560, 468, 109, 25), T("common.cancel"))) { Close(); return; }
        if (theme.Click(new Rect(678, 468, 134, 25), T("common.save"), primary: true)) Save();
    }

    private void DrawPageTab(Page target, float x, float width, string label)
    {
        if (!theme.Click(new Rect(x, 23, width, 30), label, selected: page == target) || page == target) return;
        if (CommitCurrentPage()) ShowPage(target);
    }

    private void ShowPage(Page target)
    {
        GUI.FocusControl(null);
        error = null;
        if (containerDraft != null) containerDraft.Listening = false;
        menu = Menu.None;
        page = target;
        showRules = false;
        if (target == Page.CustomTags) ResetCustomTagsPage();
        if (target == Page.CustomRules) ResetCustomRulesPage();
        if (target is not (Page.CustomTags or Page.CustomRules))
        {
            SelectRule(Math.Min(selection, rules.Count - 1));
            if (previousImeMode.HasValue) Input.imeCompositionMode = previousImeMode.Value;
            previousImeMode = null;
        }
        else if (!previousImeMode.HasValue)
        {
            previousImeMode = Input.imeCompositionMode;
            Input.imeCompositionMode = IMECompositionMode.On;
        }
    }

    private bool CommitCurrentPage() => page switch
    {
        Page.CustomTags => CommitCustomTagDraft(),
        Page.CustomRules => CommitCustomRuleDraft(),
        _ => true,
    };

    private void DrawRules(Rect panel)
    {
        theme.Surface(panel, "input", theme.Well);
        GUI.Label(new Rect(24, 83, 210, 24), showRules ? T("priority.addTitle") : T("priority.title"), theme.Heading);
        if (theme.Click(new Rect(260, 82, 116, 27), showRules ? T("common.back") : T("priority.add")))
        {
            showRules = !showRules;
            choiceScroll = Vector2.zero;
        }
        var view = new Rect(23, 118, 354, 317);
        if (showRules)
        {
            var available = candidates.Where(candidate => !rules.Any(rule => rule.Kind == candidate.Kind &&
                (candidate.Kind != RuleKind.Group || KeyComparer.Equals(rule.DisplayName, candidate.DisplayName)))).ToArray();
            choiceScroll = BeginList(view, choiceScroll, available.Length);
            if (available.Length == 0)
            {
                string message = candidates.Count == 0
                    ? T("priority.noCandidates")
                    : T("priority.allEnabled");
                GUI.Label(new Rect(6, 6, 320, 44), message, theme.Hint);
            }
            for (int i = 0; i < available.Length; i++)
            {
                var candidate = available[i];
                if (!theme.Click(new Rect(2, i * RowHeight + 2, 329, 28), "+  " + DisplayName(candidate))) continue;
                rules.Add(candidate);
                SelectRule(rules.Count - 1);
                ruleScroll.y = (rules.Count - 1) * RowHeight;
                showRules = false;
                break;
            }
            theme.EndList();
            return;
        }

        ruleScroll = BeginList(view, ruleScroll, rules.Count);
        if (rules.Count == 0)
            GUI.Label(new Rect(6, 6, 308, 44), T("priority.empty"), theme.Hint);
        for (int i = 0; i < rules.Count; i++)
        {
            SortRule rule = rules[i];
            float y = i * RowHeight + 2;
            if (theme.Click(new Rect(2, y, 240, 28), $"{i + 1:00}   {DisplayName(rule)}", selected: i == selection)) SelectRule(i);
            if (theme.Click(new Rect(247, y, 26, 28), "↑", enabled: i > 0, tooltip: T("priority.raise"))) { MoveRule(i, i - 1); break; }
            if (theme.Click(new Rect(277, y, 26, 28), "↓", enabled: i + 1 < rules.Count, tooltip: T("priority.lower"))) { MoveRule(i, i + 1); break; }
            if (theme.Click(new Rect(307, y, 26, 28), "×", tooltip: T("priority.remove")))
            {
                rules.RemoveAt(i);
                SelectRule(selection > i ? selection - 1 : Math.Min(selection, rules.Count - 1));
                break;
            }
        }
        theme.EndList();
    }

    private void DrawDetails(Rect panel)
    {
        theme.Surface(panel, "input", theme.Well);
        if (selection < 0 || selection >= rules.Count)
        {
            GUI.Label(new Rect(411, 86, 380, 28), T("priority.select"), theme.Heading);
            GUI.Label(new Rect(411, 119, 380, 48), T("priority.selectHint"), theme.Hint);
            return;
        }

        SortRule rule = rules[selection];
        GUI.Label(new Rect(411, 82, 390, 28), DisplayName(rule), theme.Heading);

        GUI.Label(new Rect(411, 111, 111, 28), T("priority.direction"), theme.Body);
        if (theme.Click(new Rect(524, 111, 134, 27), T("priority.ascending"), selected: !rule.Descending))
            rules[selection] = rule.WithDirection(false);
        if (theme.Click(new Rect(664, 111, 134, 27), T("priority.descending"), selected: rule.Descending))
            rules[selection] = rule.WithDirection(true);
        if (rule.Kind == RuleKind.Group)
        {
            GUI.Label(new Rect(411, 150, 385, 44), TagRuleDraft.CanEdit(rule)
                ? T("rule.orderHint")
                : T("rule.jsonHint"), theme.Hint);
            var groupView = new Rect(410, 197, 393, 237);
            valueScroll = BeginList(groupView, valueScroll, rule.Groups.Count);
            for (int i = 0; i < rule.Groups.Count; i++)
                GUI.Label(new Rect(3, i * RowHeight, 330, RowHeight), $"{i + 1}. {Text.GroupName(rule.Groups[i], customTags)}", theme.Body);
            theme.EndList();
            return;
        }
        if (!catalog.TryGetValue(rule.Kind, out List<Choice>? all))
        {
            var description = new GUIContent(Text.RuleDetails(rule, customTags));
            float height = Mathf.Max(44f, theme.Hint.CalcHeight(description, 385));
            GUI.Label(new Rect(411, 152, 385, height), description, theme.Hint);
            return;
        }

        GUI.Label(new Rect(411, 149, 267, 24), T("priority.order"), theme.Heading);
        if (theme.Click(new Rect(680, 148, 118, 25), T("priority.clear")))
        {
            rules[selection] = new SortRule(rule.Kind, rule.Descending, null, rule.DisplayName) { SourcePath = rule.SourcePath };
            valueScroll = Vector2.zero;
            return;
        }
        string rankingHint = rule.Kind == RuleKind.ModName
            ? T("priority.modHint")
            : T("priority.orderHint");
        GUI.Label(new Rect(411, 175, 386, 33), rankingHint, theme.Hint);
        var values = rule.OrderedValues.Where(value => rule.Kind != RuleKind.ModName ||
            !KeyComparer.Equals(value, GameItemCatalog.VanillaModId)).ToList();
        var ranked = new HashSet<string>(values, KeyComparer);
        var candidates = all.Where(choice => !ranked.Contains(choice.Key)).ToList();
        var view = new Rect(410, 212, 393, 222);
        int count = Math.Max(1, values.Count) + Math.Max(1, candidates.Count) + 2;
        valueScroll = theme.BeginList(view, valueScroll, count * 27f);
        bool changed = DrawValueRows(rule.Kind, values, candidates, all);
        theme.EndList();
        if (changed) rules[selection] = new SortRule(rule.Kind, rule.Descending, values, rule.DisplayName) { SourcePath = rule.SourcePath };
    }

    private bool DrawValueRows(RuleKind kind, List<string> values, List<Choice> candidates, List<Choice> all)
    {
        GUI.Label(new Rect(3, 0, 347, 24), T("priority.ranked"), theme.Body);
        float y = 26;
        if (values.Count == 0)
        {
            GUI.Label(new Rect(3, y, 350, 23), T("priority.unranked"), theme.Hint);
            y += 27;
        }
        for (int i = 0; i < values.Count; i++, y += 27)
        {
            string key = values[i];
            string label = Text.ValueName(kind, key, all.Find(choice => KeyComparer.Equals(choice.Key, key))?.Label);
            GUI.Label(new Rect(3, y, 267, 23), new GUIContent($"{i + 1:00}   {label}", label), theme.Body);
            if (theme.Click(new Rect(273, y, 27, 23), "↑", enabled: i > 0, tooltip: T("priority.moveUp"))) { Swap(values, i, i - 1); return true; }
            if (theme.Click(new Rect(303, y, 27, 23), "↓", enabled: i + 1 < values.Count, tooltip: T("priority.moveDown"))) { Swap(values, i, i + 1); return true; }
            if (theme.Click(new Rect(333, y, 27, 23), "×", tooltip: T("priority.removeValue"))) { values.RemoveAt(i); return true; }
        }
        GUI.Label(new Rect(3, y, 345, 24), T("priority.available"), theme.Body);
        y += 27;
        if (candidates.Count == 0)
            GUI.Label(new Rect(3, y, 351, 23), T("priority.noValues"), theme.Hint);
        foreach (Choice choice in candidates)
        {
            string label = Text.ValueName(kind, choice.Key, choice.Label);
            if (theme.Click(new Rect(3, y, 357, 23), "+  " + label, tooltip: T("priority.addValue", label))) { values.Add(choice.Key); return true; }
            y += 27;
        }
        return false;
    }

    private Vector2 BeginList(Rect view, Vector2 scroll, int count) =>
        theme.BeginList(view, scroll, count * RowHeight);

    private void ResetDraft(SortProfile profile)
    {
        rules.Clear();
        rules.AddRange(profile.Rules);
        ruleScroll = choiceScroll = valueScroll = Vector2.zero;
        SelectRule(rules.Count > 0 ? 0 : -1);
        showRules = false;
        error = null;
    }

    private void SelectRule(int index)
    {
        if (selection != index) valueScroll = Vector2.zero;
        selection = index;
    }

    private void MoveRule(int from, int to)
    {
        Swap(rules, from, to);
        if (selection == from) selection = to;
        else if (selection == to) selection = from;
    }

    private static void Swap<T>(List<T> list, int from, int to) => (list[from], list[to]) = (list[to], list[from]);

    private void Save()
    {
        try
        {
            if (!CommitCurrentPage()) return;
            bool outlinesChanged = groupOutlines != initialGroupOutlines;
            bool logsChanged = debugLogs != initialDebugLogs;
            bool styleChanged = initialStyle != theme.SelectedPack;
            bool languageChanged = initialLanguage != Text.Choice;
            var options = ContainerOptions.Active;
            bool containerChanged = options != null && containerDraft != null &&
                (containerDraft.Reverse != options.Reverse.Value || containerDraft.Key != options.Key.Value);
            if (!(outlinesChanged || logsChanged || containerChanged || styleChanged || languageChanged) || !initialProfile.Rules.SequenceEqual(rules) || !initialProfile.CustomTags.SequenceEqual(customTags))
            {
                var profile = new SortProfile(rules, customTags);
                save(profile);
                Text.RegisterNames(profile, candidates);
            }
            if (containerChanged)
            {
                options!.Reverse.Value = containerDraft!.Reverse;
                options.Key.Value = containerDraft.Key;
            }
            if (outlinesChanged) saveOutlines?.Invoke(groupOutlines);
            if (logsChanged) saveDebugLogs?.Invoke(debugLogs);
            if (styleChanged)
            {
                saveStyle?.Invoke(theme.SelectedPack);
                initialStyle = theme.SelectedPack;
            }
            if (languageChanged)
            {
                saveLanguage?.Invoke(Text.Choice);
                initialLanguage = Text.Choice;
            }
            Close();
        }
        catch (Exception exception)
        {
            error = exception is ArgumentException || exception is System.IO.InvalidDataException
                ? Text.Diagnostic(exception, "editor.invalidProfile")
                : T("editor.saveError");
            warn?.Invoke($"Could not save the inventory sort profile: {exception}");
        }
    }

    private static void AddChoice(Dictionary<string, Choice> choices, string key, string label)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        key = key.Trim();
        if (!choices.ContainsKey(key)) choices.Add(key, new Choice(key, label));
    }

    private static List<Choice> OrderChoices(Dictionary<string, Choice> choices) => choices.Values.OrderBy(choice => choice.Label, KeyComparer).ThenBy(choice => choice.Key, KeyComparer).ToList();

    public void Dispose()
    {
        Close();
        theme.Dispose();
    }

    private sealed class Choice
    {
        internal Choice(string key, string label) { Key = key; Label = label; }
        internal string Key { get; }
        internal string Label { get; }
    }
}
