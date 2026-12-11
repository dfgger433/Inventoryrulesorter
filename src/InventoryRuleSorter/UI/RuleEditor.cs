#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace InventoryRuleSorter;

/// <summary>Edits a private working copy of the shared sorting profile.</summary>
internal sealed partial class RuleEditor : IDisposable
{
    private enum Page { Priority, CustomTags, CustomRules, Debug }

    private Page page;
    private readonly List<CustomTag> customTags = new();
    private string[] nativeTags = Array.Empty<string>();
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
    private bool groupOutlines, initialGroupOutlines;
    private SortProfile initialProfile = SortProfile.Empty;
    private readonly List<SortRule> rules = new List<SortRule>();
    private readonly Dictionary<RuleKind, List<Choice>> catalog = new Dictionary<RuleKind, List<Choice>>();
    private Vector2 ruleScroll, valueScroll, choiceScroll;
    private int selection;
    private bool chinese;
    private bool showRules;
    private string? error;

    internal RuleEditor(string pluginDirectory, Action<SortProfile> save, Action<string>? warn = null, Action<bool>? saveOutlines = null)
    {
        this.save = save ?? throw new ArgumentNullException(nameof(save));
        this.warn = warn;
        this.saveOutlines = saveOutlines;
        theme = new EditorTheme(pluginDirectory, warn);
    }

    internal bool IsOpen { get; private set; }

    internal void Open(SortProfile profile, IReadOnlyList<SortRule> candidates, IEnumerable<ItemInfo> items, bool chinese = false, string packId = "modernity_dark", bool showGroupOutlines = false)
    {
        if (IsOpen) return;
        this.chinese = chinese;
        this.candidates = candidates;
        groupOutlines = initialGroupOutlines = showGroupOutlines;
        initialProfile = profile;
        page = Page.Priority;
        ResetDraft(profile);
        customTags.Clear();
        customTags.AddRange(profile.CustomTags);
        ResetCustomTagsPage();
        ResetCustomRulesPage();
        SetCatalog(items);
        theme.Select(packId);
        IsOpen = true;
    }

    internal void Close()
    {
        if (previousImeMode.HasValue) Input.imeCompositionMode = previousImeMode.Value;
        previousImeMode = null;
        IsOpen = false;
    }

    internal void SetCatalog(IEnumerable<ItemInfo> items)
    {
        var categories = new Dictionary<string, Choice>(KeyComparer);
        var slots = new Dictionary<string, Choice>(KeyComparer);
        var mods = new Dictionary<string, Choice>(KeyComparer);
        var knownTags = new SortedSet<string>(KeyComparer);
        foreach (ItemInfo item in items)
        {
            knownTags.UnionWith(item.Tags);
            AddChoice(categories, item.Category, item.Category);
            AddChoice(slots, item.EquipmentSlot, item.EquipmentSlot);
            if (item.IsVanilla) continue;
            string modKey = string.IsNullOrWhiteSpace(item.ModId) ? item.ModName : item.ModId;
            AddChoice(mods, modKey, string.IsNullOrWhiteSpace(item.ModName) ? modKey : item.ModName);
        }
        nativeTags = knownTags.ToArray();
        catalog[RuleKind.Category] = OrderChoices(categories);
        catalog[RuleKind.EquipmentSlot] = OrderChoices(slots);
        catalog[RuleKind.ModName] = OrderChoices(mods);
    }

    internal void OnGUI()
    {
        if (!IsOpen) return;
        Event evt = Event.current;
        if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape && string.IsNullOrEmpty(Input.compositionString))
        {
            if (page == Page.Priority && showRules) showRules = false;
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
            theme.InitializeStyles(chinese);
            EditorTheme.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.035f, 0.04f, 0.065f, 0.72f));
            float scale = Mathf.Min(1.5f, (Screen.width - 16f) / Width, (Screen.height - 16f) / Height);
            if (scale <= 0f) return;
            var origin = new Vector3(Mathf.Round((Screen.width - Width * scale) / 2f), Mathf.Round((Screen.height - Height * scale) / 2f), 0);
            GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1f));
            DrawEditor();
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
        theme.Surface(new Rect(22, 22, 28, 28), "sortIcon", theme.Accent);
        GUI.Label(new Rect(60, 20, 193, 36), T("Inventory sorting", "库存排序"), theme.Title);
        DrawPageTab(Page.Priority, 258, T("Rule priority", "规则优先级"));
        DrawPageTab(Page.CustomTags, 386, T("Custom tags", "自定义标签"));
        DrawPageTab(Page.CustomRules, 514, T("Custom rules", "自定义规则"));
        DrawPageTab(Page.Debug, 642, T("Debug", "调试"));
        if (theme.Click(new Rect(771, 23, 32, 28), "×")) { Close(); return; }

        switch (page)
        {
            case Page.Debug:
                theme.Surface(new Rect(14, 75, 800, 371), "well", theme.Well);
                GUI.Label(new Rect(26, 94, 480, 28), T("Group outlines", "分组边框"), theme.Heading);
                GUI.Label(new Rect(26, 136, 540, 64), T("Outline the active rule groups in the preview and NEI. Outer borders follow the first rule; inner borders show subgroups.",
                    "在预览和 NEI 目录中按启用的规则画框。外框表示第一条规则的分组，内框表示后续规则的子组。"), theme.Hint);
                if (theme.Click(new Rect(606, 96, 180, 32), groupOutlines ? T("On", "已开启") : T("Off", "已关闭"), selected: groupOutlines))
                    groupOutlines = !groupOutlines;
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
        if (theme.Click(new Rect(560, 468, 109, 25), T("Cancel", "取消"))) { Close(); return; }
        if (theme.Click(new Rect(678, 468, 134, 25), T("Save changes", "保存更改"), primary: true)) Save();
    }

    private void DrawPageTab(Page target, float x, string label)
    {
        if (!theme.Click(new Rect(x, 22, 122, 30), label, selected: page == target) || page == target) return;
        if (CommitCurrentPage()) ShowPage(target);
    }

    private void ShowPage(Page target)
    {
        GUI.FocusControl(null);
        error = null;
        page = target;
        showRules = false;
        if (target == Page.CustomTags) ResetCustomTagsPage();
        if (target == Page.CustomRules) ResetCustomRulesPage();
        if (target == Page.Priority || target == Page.Debug)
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
        theme.Surface(panel, "well", theme.Well);
        GUI.Label(new Rect(24, 83, 210, 24), showRules ? T("Add a rule", "添加规则") : T("Rule priority", "规则优先级"), theme.Heading);
        if (theme.Click(new Rect(260, 82, 116, 27), showRules ? T("Back", "返回") : T("+ Add rule", "+ 添加规则")))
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
                    ? T("Add JSON rules to the rule-candidates folder.", "请将候选规则 JSON 放入 rule-candidates 目录。")
                    : T("All available rules are enabled.", "所有可用的规则均已启用。");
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
            GUI.EndScrollView();
            return;
        }

        ruleScroll = BeginList(view, ruleScroll, rules.Count);
        if (rules.Count == 0)
            GUI.Label(new Rect(6, 6, 308, 44), T("No active rules. Add a rule to change the inventory order.", "没有启用的规则。添加规则即可更改库存顺序。"), theme.Hint);
        for (int i = 0; i < rules.Count; i++)
        {
            SortRule rule = rules[i];
            float y = i * RowHeight + 2;
            if (theme.Click(new Rect(2, y, 240, 28), $"{i + 1:00}   {DisplayName(rule)}", selected: i == selection)) SelectRule(i);
            if (theme.Click(new Rect(247, y, 26, 28), "↑", enabled: i > 0, tooltip: T("Raise priority", "提高优先级"))) { MoveRule(i, i - 1); break; }
            if (theme.Click(new Rect(277, y, 26, 28), "↓", enabled: i + 1 < rules.Count, tooltip: T("Lower priority", "降低优先级"))) { MoveRule(i, i + 1); break; }
            if (theme.Click(new Rect(307, y, 26, 28), "×", tooltip: T("Remove rule", "移除规则")))
            {
                rules.RemoveAt(i);
                SelectRule(selection > i ? selection - 1 : Math.Min(selection, rules.Count - 1));
                break;
            }
        }
        GUI.EndScrollView();
    }

    private void DrawDetails(Rect panel)
    {
        theme.Surface(panel, "well", theme.Well);
        if (selection < 0 || selection >= rules.Count)
        {
            GUI.Label(new Rect(411, 86, 380, 28), T("Select a rule", "选择规则"), theme.Heading);
            GUI.Label(new Rect(411, 119, 380, 48), T("You can change the direction and edit the value order for supported rules.", "可更改排序方向，并为支持的规则设置值的顺序。"), theme.Hint);
            return;
        }

        SortRule rule = rules[selection];
        GUI.Label(new Rect(411, 82, 390, 28), DisplayName(rule), theme.Heading);

        GUI.Label(new Rect(411, 111, 111, 28), T("Direction", "排序方向"), theme.Body);
        if (theme.Click(new Rect(524, 111, 134, 27), T("↑ Ascending", "↑ 升序"), selected: !rule.Descending))
            rules[selection] = rule.WithDirection(false);
        if (theme.Click(new Rect(664, 111, 134, 27), T("↓ Descending", "↓ 降序"), selected: rule.Descending))
            rules[selection] = rule.WithDirection(true);
        if (rule.Kind == RuleKind.Group)
        {
            GUI.Label(new Rect(411, 150, 385, 44), T("Edit group definitions in the rule JSON.", "分组条件可在规则 JSON 中编辑。"), theme.Hint);
            var groupView = new Rect(410, 197, 393, 237);
            valueScroll = BeginList(groupView, valueScroll, rule.Groups.Count);
            for (int i = 0; i < rule.Groups.Count; i++)
                GUI.Label(new Rect(3, i * RowHeight, 330, RowHeight), $"{i + 1}. {rule.Groups[i].Name}", theme.Body);
            GUI.EndScrollView();
            return;
        }
        if (!catalog.TryGetValue(rule.Kind, out List<Choice>? all))
        {
            var description = new GUIContent(RuleDescription(rule.Kind));
            float height = Mathf.Max(44f, theme.Hint.CalcHeight(description, 385));
            GUI.Label(new Rect(411, 152, 385, height), description, theme.Hint);
            return;
        }

        GUI.Label(new Rect(411, 149, 267, 24), T("Custom value order", "自定义值顺序"), theme.Heading);
        if (theme.Click(new Rect(680, 148, 118, 25), T("Clear ranking", "清空顺序")))
        {
            rules[selection] = new SortRule(rule.Kind, rule.Descending, null, rule.DisplayName);
            valueScroll = Vector2.zero;
            return;
        }
        string rankingHint = rule.Kind == RuleKind.ModName
            ? T("The base game is always the first source. Rank the other mods below.", "原版固定为此规则的第一个来源。可在下方调整其他模组。")
            : T("Ranked values come first in ascending order. Other values use the normal comparison.", "升序时按下列顺序优先排列。其他值使用常规比较方式。");
        GUI.Label(new Rect(411, 175, 386, 33), rankingHint, theme.Hint);
        var values = rule.OrderedValues.Where(value => rule.Kind != RuleKind.ModName ||
            !KeyComparer.Equals(value, GameItemCatalog.VanillaModId)).ToList();
        var ranked = new HashSet<string>(values, KeyComparer);
        var candidates = all.Where(choice => !ranked.Contains(choice.Key)).ToList();
        var view = new Rect(410, 212, 393, 222);
        int count = Math.Max(1, values.Count) + Math.Max(1, candidates.Count) + 2;
        valueScroll = GUI.BeginScrollView(view, valueScroll, new Rect(0, 0, 367, count * 27f), false, count * 27f > view.height);
        bool changed = DrawValueRows(values, candidates, all);
        GUI.EndScrollView();
        if (changed) rules[selection] = new SortRule(rule.Kind, rule.Descending, values, rule.DisplayName);
    }

    private bool DrawValueRows(List<string> values, List<Choice> candidates, List<Choice> all)
    {
        GUI.Label(new Rect(3, 0, 347, 24), T("Ranked values", "已排序的值"), theme.Body);
        float y = 26;
        if (values.Count == 0)
        {
            GUI.Label(new Rect(3, y, 350, 23), T("No custom ranking. Add values below.", "未指定顺序。可在下方添加。"), theme.Hint);
            y += 27;
        }
        for (int i = 0; i < values.Count; i++, y += 27)
        {
            string key = values[i];
            string label = all.Find(choice => KeyComparer.Equals(choice.Key, key))?.Label ?? key;
            GUI.Label(new Rect(3, y, 267, 23), new GUIContent($"{i + 1:00}   {label}", key), theme.Body);
            if (theme.Click(new Rect(273, y, 27, 23), "↑", enabled: i > 0)) { Swap(values, i, i - 1); return true; }
            if (theme.Click(new Rect(303, y, 27, 23), "↓", enabled: i + 1 < values.Count)) { Swap(values, i, i + 1); return true; }
            if (theme.Click(new Rect(333, y, 27, 23), "×", tooltip: T("Remove value", "移除值"))) { values.RemoveAt(i); return true; }
        }
        GUI.Label(new Rect(3, y, 345, 24), T("Available values", "可用值"), theme.Body);
        y += 27;
        if (candidates.Count == 0)
            GUI.Label(new Rect(3, y, 351, 23), T("No other values in the item catalog.", "物品目录中没有其他可用值。"), theme.Hint);
        foreach (Choice choice in candidates)
        {
            if (theme.Click(new Rect(3, y, 357, 23), "+  " + choice.Label, tooltip: choice.Key)) { values.Add(choice.Key); return true; }
            y += 27;
        }
        return false;
    }

    private static Vector2 BeginList(Rect view, Vector2 scroll, int count) =>
        GUI.BeginScrollView(view, scroll, new Rect(0, 0, 338, Math.Max(1, count) * RowHeight), false, count * RowHeight > view.height);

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
            bool debugChanged = groupOutlines != initialGroupOutlines;
            if (!debugChanged || !initialProfile.Rules.SequenceEqual(rules) || !initialProfile.CustomTags.SequenceEqual(customTags))
                save(new SortProfile(rules, customTags));
            if (debugChanged) saveOutlines?.Invoke(groupOutlines);
            Close();
        }
        catch (Exception exception)
        {
            error = exception is ArgumentException || exception is System.IO.InvalidDataException
                ? exception.Message
                : T("Could not save. Your edits are still here. Check the log or try again.", "未能保存。编辑内容仍在，请查看日志或重试。");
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

    private string T(string en, string zh) => chinese ? zh : en;

    private string DisplayName(SortRule rule) => rule.DisplayName ?? RuleName(rule.Kind);

    private string RuleName(RuleKind kind) => kind switch
    {
        RuleKind.Category => T("Item category", "物品类别"),
        RuleKind.EquipmentSlot => T("Equipment slot", "装备槽位"),
        RuleKind.ModName => T("Source mod", "来源模组"),
        RuleKind.Name => T("Display name", "显示名称"),
        RuleKind.Id => T("Item ID", "物品 ID"),
        RuleKind.IdCluster => T("Group by item ID", "按物品 ID 聚拢"),
        RuleKind.IdSimilarity => T("Item ID similarity", "物品 ID 相似度"),
        RuleKind.Weight => T("Weight", "重量"),
        RuleKind.Value => T("Value", "价值"),
        RuleKind.Condition => T("Condition", "状态"),
        RuleKind.Count => T("Stack count", "堆叠数量"),
        RuleKind.RegistryOrder => T("Registry order", "注册顺序"),
        RuleKind.Group => T("Custom groups", "自定义分组"),
        RuleKind.AmmoRounds => T("Loaded rounds", "已装弹药"),
        RuleKind.AmmoMaxRounds => T("Maximum rounds", "弹药容量"),
        RuleKind.BatteryCharge => T("Battery charge", "电池电量"),
        RuleKind.BatteryMaxCharge => T("Battery capacity", "电池容量"),
        RuleKind.LiquidTotal => T("Liquid amount", "液体总量"),
        RuleKind.LiquidCapacity => T("Liquid capacity", "液体容量"),
        RuleKind.MaterialRecipe => T("Materials by recipe", "材料配方分组"),
        RuleKind.LiquidContents => T("Liquid contents", "液体内容排序"),
        RuleKind.ContainerGroup => T("Solid storage containers", "容器分组"),
        RuleKind.LiquidContainerGroup => T("Liquid containers", "液体容器分组"),
        _ => kind.ToString()
    };

    private string RuleDescription(RuleKind kind) => kind switch
    {
        RuleKind.IdSimilarity => T(
            "Within ties, IDs sharing longer runs of consecutive characters are placed closer together. Matches can occur anywhere and ignore case. Empty IDs come last.",
            "前面规则打平时，两件物品的 ID 中连续相同的字符越多，就越优先排在一起。可匹配 ID 中的任意位置，忽略大小写，空 ID 始终排在末尾。"),
        RuleKind.IdCluster => T(
            "Within ties, group items with the same ID in order of first appearance, ignoring case. " +
            "Descending reverses the groups. Empty IDs come last. Later rules sort within each group.",
            "前面规则打平时，将相同 ID 的物品排在一起，忽略大小写。各组按 ID 首次出现的顺序排列，降序时反转，空 ID 始终排在末尾。后续规则只排组内物品。"),
        RuleKind.Condition => T("Compares current condition where the inventory provides it.", "当库存提供当前状态时，按该状态排序。"),
        RuleKind.Count => T("Compares quantities where the inventory provides them.", "当库存提供数量时，按数量排序。"),
        RuleKind.MaterialRecipe => T("Groups fiber and wood scraps by their recipe chains, and other products by material usage.",
            "沿配方向前、向后递归排列纤维和木屑组，其余产物按基础材料用量归组。"),
        RuleKind.LiquidContents => T("Groups liquids by crafting quality, then by liquid ID.", "先按液体制作性质归类，再按液体 ID 排序。"),
        RuleKind.ContainerGroup => T("Only solid-storage containers, sorted by maximum holding weight.", "只匹配能装物品的容器，按最大承重排序。"),
        RuleKind.LiquidContainerGroup => T("Only liquid containers. Compares maximum capacity, current volume, then liquid IDs.",
            "只匹配液体容器，依次比较最大容量、当前液量和液体 ID。"),
        _ => T("Items with the same value are compared by the next rule.", "数值相同的物品按下一条规则比较。")
    };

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
