#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private const float BlockRowHeight = 32f;
    private const float BlockIndent = 17f;
    private ScriptBlock blockRoot = ScriptBlock.Literal(false);
    // The path identifies a socket even when two subtrees contain identical expressions.
    private readonly List<int> blockPath = new();
    private readonly List<int> drawingBlockPath = new();
    private readonly List<(ScriptBlock Root, int[] Path)> blockUndo = new();
    private Vector2 blockScroll;
    private bool BlockBuilderImported { get; set; }

    private void OpenBlockBuilder(string source)
    {
        BlockBuilderImported = ScriptBlock.TryImport(source, out blockRoot);
        blockPath.Clear();
        blockUndo.Clear();
        blockScroll = Vector2.zero;
    }

    private string BuildBlockScript() => blockRoot.BuildScript();

    private void DrawBlockBuilder()
    {
        theme.Surface(new Rect(14, 75, 491, 371), "well", theme.Well);
        theme.Surface(new Rect(515, 75, 299, 371), "well", theme.Well);
        GUI.Label(new Rect(26, 82, 250, 25), T("Rule blocks", "规则积木"), theme.Heading);
        if (theme.Click(new Rect(418, 82, 75, 25), T("Undo", "撤销"), enabled: blockUndo.Count > 0))
        {
            var previous = blockUndo[blockUndo.Count - 1];
            blockUndo.RemoveAt(blockUndo.Count - 1);
            builderError = null;
            blockRoot = previous.Root;
            blockPath.Clear();
            blockPath.AddRange(previous.Path);
        }

        var view = new Rect(23, 117, 474, 319);
        var content = new Rect(0, 0, 452, blockRoot.Count * BlockRowHeight);
        blockScroll = GUI.BeginScrollView(view, blockScroll, content, false, content.height > view.height);
        drawingBlockPath.Clear();
        int row = 0;
        DrawBlockNode(blockRoot, T("Result", "结果"), ref row);
        GUI.EndScrollView();
        ScriptBlock selected = blockRoot;
        foreach (int index in blockPath) selected = selected.ChildAt(index);
        DrawBlockInspector(selected);
    }

    private void DrawBlockNode(ScriptBlock node, string socket, ref int row)
    {
        float x = 3 + drawingBlockPath.Count * BlockIndent;
        float y = row++ * BlockRowHeight + 2;
        bool selected = blockPath.Count == drawingBlockPath.Count;
        for (int i = 0; selected && i < blockPath.Count; ++i) selected = blockPath[i] == drawingBlockPath[i];
        string label = DescribeBlock(node);
        GUI.Label(new Rect(x, y, 52, 26), socket, theme.Body);
        if (theme.Click(new Rect(x + 54, y, 393 - x, 26), label, selected: selected, tooltip: label))
        {
            blockPath.Clear();
            blockPath.AddRange(drawingBlockPath);
        }
        if (node.ChildCount == 0) return;

        // The vertical rail ends at the last direct child, spanning any nested siblings in between.
        float railX = x + 6;
        float railStart = y + 27;
        for (int i = 0; i < node.ChildCount; i++)
        {
            float childCenter = row * BlockRowHeight + 15;
            EditorTheme.Fill(new Rect(railX, railStart, 2, childCenter - railStart + 1), theme.Edge);
            EditorTheme.Fill(new Rect(railX, childCenter, BlockIndent - 8, 2), theme.Edge);
            railStart = childCenter;
            drawingBlockPath.Add(i);
            DrawBlockNode(node.ChildAt(i), BlockSocket(node.Kind, i), ref row);
            drawingBlockPath.RemoveAt(drawingBlockPath.Count - 1);
        }
    }

    private string DescribeBlock(ScriptBlock node) => node.Kind switch
    {
        ScriptBlockKind.True => T("True", "真"),
        ScriptBlockKind.False => T("False", "假"),
        ScriptBlockKind.And => T("AND · Both match", "且 · 两项都匹配"),
        ScriptBlockKind.Or => T("OR · Either matches", "或 · 任一项匹配"),
        ScriptBlockKind.Not => T("NOT · Invert", "非 · 取反"),
        ScriptBlockKind.If => T("If / then / else", "如果 / 则 / 否则"),
        _ => DescribeScriptPredicate(node.Predicate!),
    };

    private string BlockSocket(ScriptBlockKind parent, int child) => parent switch
    {
        ScriptBlockKind.If => child == 0 ? T("If", "如果") : child == 1 ? T("Then", "则") : T("Else", "否则"),
        ScriptBlockKind.Not => T("Input", "输入"),
        _ => child == 0 ? T("First", "第一项") : T("Second", "第二项"),
    };

    private void DrawBlockInspector(ScriptBlock selected)
    {
        GUI.Label(new Rect(527, 82, 275, 26), T("Selected block", "选中的积木"), theme.Heading);
        string name = DescribeBlock(selected);
        GUI.Label(new Rect(527, 109, 275, 38), new GUIContent(name, name), theme.Hint);
        GUI.Label(new Rect(527, 155, 275, 23), T("Set this block to", "将此积木设为"), theme.Body);
        if (theme.Click(new Rect(527, 183, 126, 27), T("Predicate…", "选择条件…")))
            PickScriptPredicate(selected.Predicate, predicate => ReplaceSelectedBlock(ScriptBlock.Test(predicate)));
        if (theme.Click(new Rect(659, 183, 68, 27), T("True", "真"), selected: selected.Kind == ScriptBlockKind.True) && selected.Kind != ScriptBlockKind.True)
            ReplaceSelectedBlock(ScriptBlock.Literal(true));
        if (theme.Click(new Rect(733, 183, 68, 27), T("False", "假"), selected: selected.Kind == ScriptBlockKind.False) && selected.Kind != ScriptBlockKind.False)
            ReplaceSelectedBlock(ScriptBlock.Literal(false));

        EditorTheme.Fill(new Rect(527, 223, 274, 1), theme.Edge);
        GUI.Label(new Rect(527, 231, 275, 24), T("Wrap this block in", "在此积木外添加"), theme.Body);
        bool deeper = blockPath.Count + selected.Levels < ScriptBlock.MaxLevels;
        int free = ScriptBlock.MaxBlocks - blockRoot.Count;
        bool unary = deeper && free >= 1, binary = deeper && free >= 2, branch = deeper && free >= 3;
        if (theme.Click(new Rect(527, 260, 89, 27), T("AND", "且 AND"), enabled: binary))
            ReplaceSelectedBlock(ScriptBlock.And(selected, ScriptBlock.Literal(true)));
        if (theme.Click(new Rect(622, 260, 85, 27), T("OR", "或 OR"), enabled: binary))
            ReplaceSelectedBlock(ScriptBlock.Or(selected, ScriptBlock.Literal(false)));
        if (theme.Click(new Rect(713, 260, 88, 27), T("NOT", "非 NOT"), enabled: unary))
            ReplaceSelectedBlock(ScriptBlock.Not(selected));
        if (theme.Click(new Rect(527, 293, 274, 27), T("If / then / else", "如果 / 则 / 否则"), enabled: branch))
            ReplaceSelectedBlock(ScriptBlock.If(selected, ScriptBlock.Literal(true), ScriptBlock.Literal(false)));

        if (blockPath.Count > 0 && theme.Click(new Rect(527, 332, 274, 27), T("Replace parent with this block", "用此积木替换上一级"),
                tooltip: T("Keep this subtree and remove its parent and siblings.", "保留此分支，移除上一级积木及其余分支。")))
            ReplaceSelectedBlock(selected, replaceParent: true);
        string hint = branch ? T("Select an input in the tree to edit its condition or result.", "点击树中的输入项，编辑其条件或结果。")
            : T($"Visual rules allow {ScriptBlock.MaxLevels} levels and {ScriptBlock.MaxBlocks} blocks.",
                $"可视规则最多支持 {ScriptBlock.MaxLevels} 层、{ScriptBlock.MaxBlocks} 个积木。");
        GUI.Label(new Rect(527, 374, 274, 56), hint, theme.Hint);
    }

    private void ReplaceSelectedBlock(ScriptBlock replacement, bool replaceParent = false)
    {
        if (blockUndo.Count == 32) blockUndo.RemoveAt(0);
        blockUndo.Add((blockRoot, blockPath.ToArray()));
        builderError = null;
        if (replaceParent) blockPath.RemoveAt(blockPath.Count - 1);
        blockRoot = ReplaceAtPath(blockRoot, 0, replacement);
    }

    private ScriptBlock ReplaceAtPath(ScriptBlock node, int depth, ScriptBlock replacement)
    {
        if (depth == blockPath.Count) return replacement;
        int index = blockPath[depth];
        return node.WithChild(index, ReplaceAtPath(node.ChildAt(index), depth + 1, replacement));
    }
}
