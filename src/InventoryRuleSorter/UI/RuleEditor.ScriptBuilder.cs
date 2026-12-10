#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private enum ScriptView { None, Blocks, Options }
    private ScriptView scriptView;
    private bool reviewScript, needsReplacement;
    private string originalScript = string.Empty, initialGenerated = string.Empty, generatedScript = string.Empty;
    private string scriptToApply = string.Empty;
    private string? builderError;
    private Vector2 reviewScroll;
    private Action<string>? acceptBuilder;
    private IReadOnlyList<ItemInfo> scriptCatalog = Array.Empty<ItemInfo>();

    private void DrawBuilderButtons(Rect area, string source, Action<string> accept)
    {
        float w = (area.width - 6) / 2;
        if (theme.Click(new Rect(area.x, area.y, w, area.height), T("Blocks", "图形编程")))
            StartBuilder(ScriptView.Blocks, source, accept);
        if (theme.Click(new Rect(area.x + w + 6, area.y, w, area.height), T("Options", "选项编程")))
            StartBuilder(ScriptView.Options, source, accept);
    }

    private void StartBuilder(ScriptView view, string source, Action<string> accept)
    {
        if (view == ScriptView.Blocks) OpenBlockBuilder(source);
        else OpenOptionBuilder(BlockGraphFile.Executable(source));
        scriptView = view;
        acceptBuilder = accept;
        originalScript = source;
        bool imported = view == ScriptView.Blocks ? BlockBuilderImported : OptionBuilderImported;
        needsReplacement = !string.IsNullOrWhiteSpace(source) && !imported;
        initialGenerated = imported ? GenerateBuilderScript() : string.Empty;
        builderError = null;
        reviewScript = false;
        GUI.FocusControl(null);
    }

    private string GenerateBuilderScript() => scriptView == ScriptView.Blocks ? BuildBlockScript() : BuildOptionScript();

    private void CloseBuilder()
    {
        CancelScriptPicker();
        if (scriptView == ScriptView.Blocks) ResetGraphCanvas();
        scriptView = ScriptView.None;
        acceptBuilder = null;
        reviewScript = needsReplacement = false;
        originalScript = initialGenerated = generatedScript = scriptToApply = string.Empty;
        builderError = null;
    }

    private void BackInBuilder()
    {
        if (ScriptPickerOpen) CancelScriptPicker();
        else if (reviewScript) reviewScript = false;
        else if (scriptView != ScriptView.Blocks || !BackInGraphCanvas()) CloseBuilder();
        GUI.FocusControl(null);
    }

    private void DrawScriptBuilder()
    {
        string title = scriptView == ScriptView.Blocks ? T("Block editor", "图形编程") : T("Option editor", "选项编程");
        GUI.Label(new Rect(60, 17, 710, 31), title, theme.Title);
        GUI.Label(new Rect(60, 43, 740, 18), page == Page.CustomRules ? T("Custom rule / JavaScript", "自定义规则 / JavaScript") : T("Custom tag / JavaScript", "自定义标签 / JavaScript"), theme.HeaderHint);
        if (ScriptPickerOpen) { DrawScriptPicker(); return; }

        if (reviewScript)
        {
            theme.Surface(new Rect(14, 75, 800, 371), "well", theme.Well);
            GUI.Label(new Rect(26, 83, 775, 28), T("Generated JavaScript", "生成的 JavaScript"), theme.Heading);
            var view = new Rect(25, 117, 778, 315);
            float width = view.width - 22;
            var area = new Rect(0, 0, width, Mathf.Max(view.height, theme.TextArea.CalcHeight(new GUIContent(generatedScript), width) + 10));
            reviewScroll = GUI.BeginScrollView(view, reviewScroll, area, false, true);
            GUI.Label(area, generatedScript, theme.TextArea);
            GUI.EndScrollView();
        }
        else if (scriptView == ScriptView.Blocks) DrawBlockBuilder();
        else DrawOptionBuilder();

        EditorTheme.Fill(new Rect(15, 456, Width - 30, 1), theme.Edge);
        string hint = builderError ?? (needsReplacement ? T("Existing source cannot be imported. Applying will replace it.", "无法导入现有源码；应用时将替换原脚本。") : GUI.tooltip);
        if (!string.IsNullOrEmpty(hint)) GUI.Label(new Rect(20, 458, 476, 44), hint, builderError != null || needsReplacement ? theme.Error : theme.FooterHint);
        if (theme.Click(new Rect(501, 466, 126, 28), reviewScript ? T("Back to editor", "返回编辑") : T("Cancel", "取消")))
        {
            if (reviewScript) reviewScript = false;
            else CloseBuilder();
            GUI.FocusControl(null);
            return;
        }
        string command = !reviewScript ? T("Preview JavaScript", "预览 JavaScript") : needsReplacement ? T("Replace draft script", "确认替换草稿脚本") : T("Apply to draft", "应用到草稿");
        if (!theme.Click(new Rect(634, 466, 178, 28), command, primary: true)) return;
        if (!reviewScript)
        {
            try
            {
                var generated = GenerateBuilderScript();
                bool unchanged = initialGenerated.Length != 0 && generated == initialGenerated &&
                    (scriptView != ScriptView.Blocks || !BlockGraphChanged);
                scriptToApply = unchanged ? originalScript : scriptView == ScriptView.Blocks ? BlockGraphLayoutSource(generated) : generated;
                generatedScript = BlockGraphFile.Executable(scriptToApply);
                _ = new DynamicTagCondition(scriptToApply);
                reviewScroll = Vector2.zero;
                reviewScript = true;
                builderError = null;
            }
            catch (ArgumentException ex) { builderError = ex.Message; }
            GUI.FocusControl(null);
            return;
        }
        acceptBuilder?.Invoke(scriptToApply);
        CloseBuilder();
        GUI.FocusControl(null);
    }
}
