#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private static readonly Rect GraphViewport = new(16, 108, 796, 298);
    private const float GraphCardWidth = 152, GraphHeaderHeight = 24, GraphPortPitch = 21;
    private static readonly GraphKind[] RootPalette = { GraphKind.Input, GraphKind.Predicate, GraphKind.True, GraphKind.False, GraphKind.And, GraphKind.Or, GraphKind.Not, GraphKind.If, GraphKind.Include, GraphKind.Exclude, GraphKind.Module };
    private static readonly GraphKind[] ModulePalette = { GraphKind.Inlet, GraphKind.Outlet, GraphKind.Predicate, GraphKind.True, GraphKind.False, GraphKind.And, GraphKind.Or, GraphKind.Not, GraphKind.If, GraphKind.Module };
    private enum GraphGesture { None, Move, Pan, Wire, Palette }

    private BlockGraph blockGraph = null!;
    private readonly List<(GraphNode Module, Vector2 ParentPan)> graphTrail = new();
    private BlockGraph CanvasGraph => graphTrail.Count == 0 ? blockGraph : graphTrail[graphTrail.Count - 1].Module.Body!;
    private readonly List<(string Snapshot, bool WasChanged)> graphUndo = new();
    private GraphNode? graphSelection, graphRenaming;
    private bool graphMoveRecorded;
    private int? graphPort;
    private bool graphOutput;
    private Vector2 graphPan, graphGrabPoint, graphGrabOrigin;
    private GraphGesture graphGesture;
    private GraphKind graphPaletteKind;
    private int graphHotId;
    private GUIStyle? graphLabelBasis, graphLeftLabel, graphRightLabel;
    private bool BlockBuilderImported { get; set; }
    private bool BlockGraphChanged { get; set; }

    private void OpenBlockBuilder(string source)
    {
        ResetGraphCanvas();
        BlockBuilderImported = BlockGraphFile.TryOpen(source, out blockGraph) || BlockGraphCompiler.TryImportExpression(BlockGraphFile.Executable(source), out blockGraph);
        if (!BlockBuilderImported) blockGraph = BlockGraphFile.Starter();
        RevealGraph();
        BlockGraphChanged = false;
    }

    private string BuildBlockScript() => BlockGraphCompiler.Build(blockGraph);
    private string BlockGraphLayoutSource(string generated) => BlockGraphFile.Pack(blockGraph, generated);

    private void ResetGraphCanvas()
    {
        ReleaseGraphGesture();
        graphTrail.Clear();
        graphUndo.Clear();
        graphPan = Vector2.zero;
        SelectGraphNode(null);
    }

    private bool BackInGraphCanvas()
    {
        if (graphGesture != GraphGesture.None) { ReleaseGraphGesture(); return true; }
        if (graphTrail.Count == 0) return false;
        var previous = graphTrail[graphTrail.Count - 1];
        graphTrail.RemoveAt(graphTrail.Count - 1);
        graphPan = previous.ParentPan;
        SelectGraphNode(previous.Module);
        builderError = null;
        return true;
    }

    private void OpenGraphModule(GraphNode module)
    {
        ReleaseGraphGesture();
        graphTrail.Add((module, graphPan));
        SelectGraphNode(null);
        RevealGraph();
        builderError = null;
    }

    private void RevealGraph()
    {
        graphPan = Vector2.zero;
        var visible = new Rect(Vector2.zero, GraphViewport.size);
        foreach (var node in CanvasGraph.Nodes)
            if (visible.Contains(new Vector2(node.X + GraphCardWidth / 2, node.Y + GraphHeaderHeight / 2))) return;
        if (CanvasGraph.Nodes.Count > 0) FocusGraphNode(CanvasGraph.Nodes[0]);
    }

    private void FocusGraphNode(GraphNode node) => graphPan = new Vector2(24 - node.X, 24 - node.Y);
    private void SelectGraphNode(GraphNode? node) { graphSelection = node; graphPort = null; graphRenaming = null; }
    private void MarkGraphChanged() { BlockGraphChanged = true; builderError = null; }

    private void RecordGraphUndo(string snapshot)
    {
        if (graphUndo.Count == 32) graphUndo.RemoveAt(0);
        graphUndo.Add((snapshot, BlockGraphChanged));
        graphRenaming = null;
    }

    private void EditGraph(Action edit)
    {
        string before = BlockGraphFile.Snapshot(blockGraph);
        edit();
        RecordGraphUndo(before);
        MarkGraphChanged();
    }

    private void UndoGraphEdit()
    {
        if (graphUndo.Count == 0) return;
        ReleaseGraphGesture();
        var step = graphUndo[graphUndo.Count - 1];
        blockGraph = BlockGraphFile.Restore(step.Snapshot);
        graphUndo.RemoveAt(graphUndo.Count - 1);
        var scope = blockGraph;
        for (int i = 0; i < graphTrail.Count; i++)
        {
            var frame = graphTrail[i];
            var module = scope.Find(frame.Module.Id);
            if (module?.Body == null)
            {
                graphTrail.RemoveRange(i, graphTrail.Count - i);
                graphPan = frame.ParentPan;
                break;
            }
            graphTrail[i] = (module, frame.ParentPan);
            scope = module.Body;
        }
        SelectGraphNode(null);
        BlockGraphChanged = step.WasChanged;
        builderError = null;
        GUI.FocusControl(null);
    }

    private void ReleaseGraphGesture()
    {
        // An external close can also run between OnGUI calls. Only release a control we own.
        if (graphHotId != 0 && GUIUtility.hotControl == graphHotId) GUIUtility.hotControl = 0;
        graphHotId = 0;
        graphGesture = GraphGesture.None;
    }

    private void DrawBlockBuilder()
    {
        if (!ReferenceEquals(graphLabelBasis, theme.Body))
        {
            graphLabelBasis = theme.Body;
            graphLeftLabel = new GUIStyle(theme.Body) { fontSize = 12 };
            graphRightLabel = new GUIStyle(graphLeftLabel) { alignment = TextAnchor.MiddleRight };
        }
        var palette = graphTrail.Count == 0 ? RootPalette : ModulePalette;
        // Sample before BeginGroup so palette, clipped canvas, and out-of-bounds drags share one origin.
        Vector2 cursor = GraphPointerPosition();
        int control = GUIUtility.GetControlID("irs-graph-canvas".GetHashCode(), FocusType.Passive);
        HandleGraphInput(Event.current, cursor, control, palette);
        theme.Surface(new Rect(14, 75, 800, 371), "well", theme.Well);
        for (int i = 0; i < palette.Length; i++)
        {
            GraphKind kind = palette[i];
            GUI.SetNextControlName("irs-graph-add-" + kind);
            if (theme.Click(GraphPaletteRect(i, palette.Length), GraphKindLabel(kind), selected: graphGesture == GraphGesture.Palette && graphPaletteKind == kind,
                    tooltip: T("Click to add, or drag onto the canvas.", "点击添加，或拖到画布上。")))
                AddGraphNode(kind, FreeGraphPosition());
        }
        GUI.BeginGroup(GraphViewport);
        try { DrawGraphContents(cursor - GraphViewport.position); }
        finally { GUI.EndGroup(); }
        DrawGraphInspector();
    }

    private static Vector2 GraphPointerPosition()
    {
        // The host positions and scales the whole editor through GUI.matrix. Read in unscaled GUI
        // coordinates first, then invert the host transform exactly once, including its translation.
        Matrix4x4 matrix = GUI.matrix;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            return matrix.inverse.MultiplyPoint3x4(Event.current.mousePosition);
        }
        finally { GUI.matrix = matrix; }
    }

    private static Rect GraphPaletteRect(int index, int count)
    {
        float pitch = 792f / count;
        return new Rect(20 + index * pitch, 79, pitch - 4, 25);
    }

    private static Rect GraphCard(GraphNode node)
    {
        int rows = Math.Max(node.Inputs.Count, node.Outputs.Count);
        float detail = node.Kind == GraphKind.Predicate || (node.Kind == GraphKind.Module && rows == 0) ? GraphPortPitch : 0;
        return new Rect(node.X, node.Y, GraphCardWidth, GraphHeaderHeight + rows * GraphPortPitch + detail + 5);
    }

    private static Vector2 GraphSocket(GraphNode node, bool output, int index) =>
        new(node.X + (output ? GraphCardWidth - 7 : 7), node.Y + GraphHeaderHeight + 12 + index * GraphPortPitch);

    private static int GraphPortIndex(GraphNode node, bool output, int id)
    {
        var ports = output ? node.Outputs : node.Inputs;
        for (int i = 0; i < ports.Count; i++) if (ports[i].Id == id) return i;
        return -1;
    }

    private GraphNode? GraphHit(Vector2 world, out bool output, out int index)
    {
        var nodes = CanvasGraph.Nodes;
        GraphNode? hit = graphSelection != null && GraphCard(graphSelection).Contains(world) ? graphSelection : null;
        for (int i = nodes.Count - 1; i >= 0 && hit == null; i--)
            if (GraphCard(nodes[i]).Contains(world)) hit = nodes[i];
        output = false;
        index = -1;
        if (hit == null) return null;
        output = world.x >= hit.X + GraphCardWidth / 2;
        int row = Mathf.FloorToInt((world.y - hit.Y - GraphHeaderHeight - 1) / GraphPortPitch);
        var ports = output ? hit.Outputs : hit.Inputs;
        if (row >= 0 && row < ports.Count && Mathf.Abs(world.x - GraphSocket(hit, output, row).x) <= 12) index = row;
        return hit;
    }

    private void HandleGraphInput(Event evt, Vector2 cursor, int control, GraphKind[] palette)
    {
        if (graphGesture != GraphGesture.None)
        {
            if (GUIUtility.hotControl != graphHotId || evt.rawType == EventType.Ignore || evt.rawType == EventType.MouseLeaveWindow)
                ReleaseGraphGesture();
            else if (evt.type == EventType.MouseDrag || evt.rawType == EventType.MouseUp)
            {
                ContinueGraphGesture(evt, cursor, palette);
                return;
            }
        }
        if (graphGesture != GraphGesture.None || GUIUtility.hotControl != 0) return;
        bool editingName = GUI.GetNameOfFocusedControl() == "irs-graph-name";
        if (!editingName) graphRenaming = null;
        if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Z && (evt.control || evt.command) && !evt.shift && !editingName && graphUndo.Count > 0)
        {
            UndoGraphEdit();
            evt.Use();
            return;
        }
        if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Delete && graphSelection != null && !editingName)
        {
            if (graphPort.HasValue) DisconnectGraphPort();
            else DeleteGraphSelection();
            evt.Use();
            return;
        }
        if (evt.type == EventType.ScrollWheel && GraphViewport.Contains(cursor))
        {
            graphPan -= (evt.shift ? new Vector2(evt.delta.y, 0) : evt.delta) * 18;
            evt.Use();
            return;
        }
        if (evt.type != EventType.MouseDown) return;
        if (evt.button == 0)
        {
            for (int i = 0; i < palette.Length; i++)
            {
                if (!GraphPaletteRect(i, palette.Length).Contains(cursor)) continue;
                graphPaletteKind = palette[i];
                BeginGraphGesture(GraphGesture.Palette, evt, control, cursor);
                return;
            }
        }
        if (!GraphViewport.Contains(cursor) || evt.button > 2) return;
        GUI.FocusControl(null);
        var world = cursor - GraphViewport.position - graphPan;
        var hit = GraphHit(world, out bool output, out int index);
        if (evt.button == 2 || (hit == null && evt.button == 0))
        {
            if (evt.button == 0) SelectGraphNode(null);
            graphGrabOrigin = graphPan;
            BeginGraphGesture(GraphGesture.Pan, evt, control, cursor);
            return;
        }
        if (hit == null) return;
        SelectGraphNode(hit);
        if (index >= 0)
        {
            graphOutput = output;
            graphPort = (output ? hit.Outputs : hit.Inputs)[index].Id;
            if (evt.button == 1) DisconnectGraphPort();
            else if (output) { BeginGraphGesture(GraphGesture.Wire, evt, control, cursor); return; }
        }
        else if (evt.button == 0 && world.y < hit.Y + GraphHeaderHeight)
        {
            if (hit.Kind == GraphKind.Module && evt.clickCount == 2) OpenGraphModule(hit);
            else
            {
                graphGrabOrigin = new Vector2(hit.X, hit.Y);
                BeginGraphGesture(GraphGesture.Move, evt, control, cursor);
                return;
            }
        }
        evt.Use();
    }

    private void BeginGraphGesture(GraphGesture gesture, Event evt, int control, Vector2 cursor)
    {
        GUI.FocusControl(null);
        graphGesture = gesture;
        graphMoveRecorded = false;
        graphGrabPoint = cursor;
        graphHotId = GUIUtility.hotControl = control;
        evt.Use();
    }

    private void ContinueGraphGesture(Event evt, Vector2 cursor, GraphKind[] palette)
    {
        Vector2 delta = cursor - graphGrabPoint;
        bool released = evt.rawType == EventType.MouseUp;
        if (graphGesture == GraphGesture.Pan) graphPan = graphGrabOrigin + delta;
        else if (graphGesture == GraphGesture.Move && graphSelection != null)
        {
            var position = graphGrabOrigin + delta;
            if (graphSelection.X != position.x || graphSelection.Y != position.y)
            {
                if (!graphMoveRecorded)
                {
                    RecordGraphUndo(BlockGraphFile.Snapshot(blockGraph));
                    graphMoveRecorded = true;
                }
                graphSelection.X = position.x;
                graphSelection.Y = position.y;
                MarkGraphChanged();
            }
        }
        else if (released && graphGesture == GraphGesture.Wire && graphSelection != null && graphPort.HasValue)
        {
            var hit = GraphHit(cursor - GraphViewport.position - graphPan, out bool output, out int index);
            if (GraphViewport.Contains(cursor) && hit != null && !output && index >= 0)
            {
                try
                {
                    int from = graphSelection.Id, fromPort = graphPort.Value, to = hit.Id, toPort = hit.Inputs[index].Id;
                    if (!CanvasGraph.Edges.Exists(w => w.From == from && w.Output == fromPort && w.To == to && w.Input == toPort))
                        EditGraph(() => CanvasGraph.Connect(from, fromPort, to, toPort));
                    else builderError = null;
                }
                catch (ArgumentException ex) { builderError = ConnectionError(ex); }
            }
            else if (delta.sqrMagnitude > 9) builderError = T("Drop the wire on an input socket with the same signal.", "请将连线拖到信号类型相同的输入端口。");
        }
        else if (released && graphGesture == GraphGesture.Palette)
        {
            var kind = graphPaletteKind;
            ReleaseGraphGesture();
            if (GraphViewport.Contains(cursor)) AddGraphNode(kind, cursor - GraphViewport.position - graphPan - new Vector2(GraphCardWidth / 2, GraphHeaderHeight / 2));
            else if (GraphPaletteRect(Array.IndexOf(palette, kind), palette.Length).Contains(cursor)) AddGraphNode(kind, FreeGraphPosition());
        }
        if (released) ReleaseGraphGesture();
        evt.Use();
    }

    private string ConnectionError(ArgumentException error) => error.Message switch
    {
        "Both ports must carry the same signal type." => T(error.Message, "两个端口的信号类型必须一致。请将数据连到数据、条件连到条件。"),
        "This connection would create a cycle." => T(error.Message, "这条连线会形成循环。请将输出连到下游积木。"),
        _ => T(error.Message, "无法连接。" + error.Message)
    };

    private Vector2 FreeGraphPosition()
    {
        for (int row = 0; row < 3; row++)
        for (int column = 0; column < 4; column++)
        {
            Vector2 candidate = new Vector2(18 + column * 194, 15 + row * 94) - graphPan;
            var area = new Rect(candidate, new Vector2(GraphCardWidth + 10, 77));
            if (!CanvasGraph.Nodes.Exists(node => area.Overlaps(GraphCard(node)))) return candidate;
        }
        return new Vector2(135 + CanvasGraph.Nodes.Count % 9 * 16, 65 + CanvasGraph.Nodes.Count % 6 * 15) - graphPan;
    }

    private void AddGraphNode(GraphKind kind, Vector2 position)
    {
        var graph = CanvasGraph;
        if (kind == GraphKind.Predicate) PickScriptPredicate(null, predicate => Add(predicate));
        else Add(null);

        void Add(ScriptPredicate? predicate)
        {
            try
            {
                EditGraph(() =>
                {
                    var node = graph.Add(kind, position.x, position.y);
                    if (predicate != null) node.Predicate = predicate;
                    if (kind is GraphKind.Module or GraphKind.Inlet or GraphKind.Outlet)
                        node.Name = GraphKindLabel(kind) + " " + node.Id;
                    SelectGraphNode(node);
                });
            }
            catch (ArgumentException ex) { builderError = ex.Message; }
        }
    }

    private void DeleteGraphSelection()
    {
        if (graphSelection == null) return;
        EditGraph(() => CanvasGraph.Remove(graphSelection.Id));
        SelectGraphNode(null);
        GUI.FocusControl(null);
    }

    private bool MatchesGraphPort(GraphEdge edge) => graphSelection != null && graphPort.HasValue &&
        (graphOutput ? edge.From == graphSelection.Id && edge.Output == graphPort.Value : edge.To == graphSelection.Id && edge.Input == graphPort.Value);

    private void DisconnectGraphPort()
    {
        var edges = CanvasGraph.Edges;
        if (!edges.Exists(MatchesGraphPort)) return;
        EditGraph(() =>
        {
            for (int i = edges.Count - 1; i >= 0; i--)
            {
                var edge = edges[i];
                if (MatchesGraphPort(edge)) CanvasGraph.Disconnect(edge.To, edge.Input);
            }
        });
    }

    private void DrawGraphContents(Vector2 cursor)
    {
        if (Event.current.type != EventType.Repaint) return;
        Color grid = theme.Edge;
        grid.a = 0.21f;
        for (float x = graphPan.x % 24; x < GraphViewport.width; x += 24) EditorTheme.Fill(new Rect(x, 0, 1, GraphViewport.height), grid);
        for (float y = graphPan.y % 24; y < GraphViewport.height; y += 24) EditorTheme.Fill(new Rect(0, y, GraphViewport.width, 1), grid);
        foreach (var edge in CanvasGraph.Edges)
        {
            var from = CanvasGraph.Find(edge.From);
            var to = CanvasGraph.Find(edge.To);
            if (from == null || to == null) continue;
            int start = GraphPortIndex(from, true, edge.Output), end = GraphPortIndex(to, false, edge.Input);
            if (start < 0 || end < 0) continue;
            DrawGraphWire(GraphSocket(from, true, start) + graphPan, GraphSocket(to, false, end) + graphPan, GraphSignalColor(from.Outputs[start].Signal));
        }
        foreach (var node in CanvasGraph.Nodes) if (node != graphSelection) DrawGraphCard(node);
        if (graphSelection != null) DrawGraphCard(graphSelection);
        if (graphGesture == GraphGesture.Wire && graphSelection != null && graphPort.HasValue)
        {
            int start = GraphPortIndex(graphSelection, true, graphPort.Value);
            if (start < 0) return;
            var target = GraphHit(cursor - graphPan, out bool output, out int index);
            Color color = GraphSignalColor(graphSelection.Outputs[start].Signal);
            if (target != null && index >= 0 && !output)
            {
                if (!CanvasGraph.CanConnect(graphSelection.Id, graphPort.Value, target.Id, target.Inputs[index].Id)) color = theme.Error.normal.textColor;
                cursor = GraphSocket(target, false, index) + graphPan;
                EditorTheme.Fill(new Rect(cursor.x - 6, cursor.y - 6, 12, 12), color);
            }
            DrawGraphWire(GraphSocket(graphSelection, true, start) + graphPan, cursor, color);
        }
        if (graphGesture == GraphGesture.Palette && new Rect(Vector2.zero, GraphViewport.size).Contains(cursor))
        {
            var head = new Rect(cursor.x - GraphCardWidth / 2, cursor.y - GraphHeaderHeight / 2, GraphCardWidth, GraphHeaderHeight);
            EditorTheme.Fill(head, theme.Header);
            GUI.Label(new Rect(head.x + 8, head.y, head.width - 16, head.height), GraphKindLabel(graphPaletteKind), theme.Body);
        }
    }

    // Axis-aligned segments stay sharp under the host scale and clip naturally inside the IMGUI group.
    private static void DrawGraphWire(Vector2 a, Vector2 b, Color color)
    {
        float startX = a.x + 17, endX = b.x - 17;
        if (startX <= endX)
        {
            float middle = Mathf.Round((startX + endX) / 2);
            Horizontal(a.x, middle, a.y); Vertical(a.y, b.y, middle); Horizontal(middle, b.x, b.y);
        }
        else
        {
            float lane = Mathf.Abs(a.y - b.y) < 32 ? Mathf.Min(a.y, b.y) - 43 : Mathf.Round((a.y + b.y) / 2);
            Horizontal(a.x, startX, a.y); Vertical(a.y, lane, startX); Horizontal(startX, endX, lane);
            Vertical(lane, b.y, endX); Horizontal(endX, b.x, b.y);
        }
        void Horizontal(float x1, float x2, float y) => EditorTheme.Fill(new Rect(Mathf.Min(x1, x2) - 1, y - 1, Mathf.Abs(x2 - x1) + 2, 2), color);
        void Vertical(float y1, float y2, float x) => EditorTheme.Fill(new Rect(x - 1, Mathf.Min(y1, y2) - 1, 2, Mathf.Abs(y2 - y1) + 2), color);
    }

    private Color GraphSignalColor(GraphSignal signal) => signal == GraphSignal.Condition ? theme.Accent : Color.Lerp(new Color32(37, 139, 142, 255), theme.Body.normal.textColor, 0.44f);

    private void DrawGraphCard(GraphNode node)
    {
        Rect card = GraphCard(node);
        card.position += graphPan;
        if (!card.Overlaps(new Rect(Vector2.zero, GraphViewport.size))) return;
        EditorTheme.Fill(card, node == graphSelection ? theme.Accent : theme.Edge);
        EditorTheme.Fill(new Rect(card.x + 2, card.y + 2, card.width - 4, card.height - 4), theme.Panel);
        EditorTheme.Fill(new Rect(card.x + 2, card.y + 2, card.width - 4, GraphHeaderHeight - 2), theme.Header);
        string title = GraphTitle(node);
        GUI.Label(new Rect(card.x + 8, card.y, card.width - 16, GraphHeaderHeight), new GUIContent(title, title), theme.Body);
        DrawSide(false, node.Inputs);
        DrawSide(true, node.Outputs);
        string detail = node.Kind == GraphKind.Predicate && node.Predicate != null ? DescribeScriptPredicate(node.Predicate) :
            node.Kind == GraphKind.Module && node.Inputs.Count + node.Outputs.Count == 0 ? T("Edit body to add ports", "编辑内部以添加端口") : "";
        if (detail.Length > 0) GUI.Label(new Rect(card.x + 8, card.yMax - 25, card.width - 16, 21), new GUIContent(detail, detail), graphLeftLabel!);

        void DrawSide(bool output, IReadOnlyList<GraphPort> ports)
        {
            var other = output ? node.Inputs : node.Outputs;
            for (int i = 0; i < ports.Count; i++)
            {
                var port = ports[i];
                Vector2 p = GraphSocket(node, output, i) + graphPan;
                if (p.y < -10 || p.y > GraphViewport.height + 10) continue;
                float w = other.Count <= i ? GraphCardWidth - 36 : GraphCardWidth / 2 - 16;
                string text = GraphPortLabel(node, output, i);
                GUI.Label(new Rect(output ? p.x - 8 - w : p.x + 8, p.y - 10, w, 20), new GUIContent(text, text), output ? graphRightLabel! : graphLeftLabel!);
                bool selected = graphSelection == node && graphPort == port.Id && graphOutput == output;
                if (selected) EditorTheme.Fill(new Rect(p.x - 6, p.y - 6, 12, 12), theme.Body.normal.textColor);
                EditorTheme.Fill(new Rect(p.x - 4, p.y - 4, 8, 8), GraphSignalColor(port.Signal));
                if (!output) EditorTheme.Fill(new Rect(p.x - 2, p.y - 2, 4, 4), theme.Panel);
            }
        }
    }

    private string GraphTitle(GraphNode node) => node.Kind is GraphKind.Module or GraphKind.Inlet or GraphKind.Outlet && !string.IsNullOrWhiteSpace(node.Name)
        ? node.Name : GraphKindLabel(node.Kind);

    private string GraphPortLabel(GraphNode node, bool output, int index)
    {
        var port = (output ? node.Outputs : node.Inputs)[index];
        if (node.Kind == GraphKind.Module) return port.Name;
        if (node.Kind == GraphKind.If && output) return index == 0 ? T("True", "真") : T("False", "假");
        if (node.Kind is GraphKind.And or GraphKind.Or && !output) return index == 0 ? "A" : "B";
        return GraphSignalLabel(port.Signal);
    }

    private string GraphSignalLabel(GraphSignal signal) => signal == GraphSignal.Data ? T("Data", "数据") : T("Condition", "条件");
    private string GraphKindLabel(GraphKind kind) => kind switch
    {
        GraphKind.Input => T("Input", "输入"), GraphKind.Include => T("Include", "包含"), GraphKind.Exclude => T("Exclude", "不包含"),
        GraphKind.Predicate => T("Test", "判定"), GraphKind.True => T("True", "真"), GraphKind.False => T("False", "假"),
        GraphKind.And => T("AND", "且"), GraphKind.Or => T("OR", "或"), GraphKind.Not => T("NOT", "非"), GraphKind.If => T("IF", "如果"),
        GraphKind.Inlet => T("Inlet", "输入接口"), GraphKind.Outlet => T("Outlet", "输出接口"), _ => T("Module", "空模块")
    };

    private void DrawGraphInspector()
    {
        EditorTheme.Fill(new Rect(16, 406, 796, 1), theme.Edge);
        float x = 21;
        if (graphTrail.Count > 0)
        {
            string name = GraphTitle(graphTrail[graphTrail.Count - 1].Module);
            GUI.SetNextControlName("irs-graph-back");
            if (theme.Click(new Rect(x, 412, 107, 27), "‹ " + name, tooltip: T("Back to parent graph", "返回上一级画布"))) { BackInGraphCanvas(); return; }
            x += 114;
        }
        GUI.SetNextControlName("irs-graph-undo");
        if (theme.Click(new Rect(650, 412, 59, 27), T("Undo", "撤销"), enabled: graphUndo.Count > 0, tooltip: T("Undo the last edit (Ctrl+Z)", "撤销上次编辑（Ctrl+Z）"))) { UndoGraphEdit(); return; }
        var node = graphSelection;
        if (node == null)
        {
            GUI.Label(new Rect(x + 3, 408, 638 - x, 36), T("Drag a block here. Wire outputs to inputs. Drag empty space to pan.", "拖入积木，将输出连到输入。拖动画布空白处可平移。"), theme.Hint);
            GUI.SetNextControlName("irs-graph-home");
            if (theme.Click(new Rect(721, 412, 84, 27), T("Home", "定位起点"), enabled: CanvasGraph.Nodes.Count > 0)) FocusGraphNode(CanvasGraph.Nodes[0]);
            return;
        }
        if (graphPort.HasValue && GraphPortIndex(node, graphOutput, graphPort.Value) is int index && index >= 0)
        {
            var p = (graphOutput ? node.Outputs : node.Inputs)[index];
            string direction = graphOutput ? T("Output", "输出") : T("Input", "输入");
            string text = GraphTitle(node) + "  /  " + direction + "  ·  " + GraphPortLabel(node, graphOutput, index) + "  (" + GraphSignalLabel(p.Signal) + ")";
            GUI.Label(new Rect(x, 409, 511 - x, 32), new GUIContent(text, text), theme.Body);
            GUI.SetNextControlName("irs-graph-disconnect");
            if (theme.Click(new Rect(517, 412, 127, 27), graphOutput ? T("Disconnect output", "断开输出连线") : T("Disconnect input", "断开输入连线"), enabled: CanvasGraph.Edges.Exists(MatchesGraphPort)))
                DisconnectGraphPort();
        }
        else if (node.Kind is GraphKind.Module or GraphKind.Inlet or GraphKind.Outlet)
        {
            GUI.Label(new Rect(x, 410, 48, 31), T("Name", "名称"), theme.Body);
            GUI.SetNextControlName("irs-graph-name");
            string name = GUI.TextField(new Rect(x + 47, 412, 220, 27), node.Name, theme.TextField);
            if (name != node.Name)
            {
                if (graphRenaming != node) RecordGraphUndo(BlockGraphFile.Snapshot(blockGraph));
                graphRenaming = node;
                node.Name = name;
                MarkGraphChanged();
            }
            if (node.Kind == GraphKind.Module)
            {
                GUI.SetNextControlName("irs-graph-body");
                if (theme.Click(new Rect(x + 276, 412, 127, 27), T("Edit body ›", "编辑内部 ›"))) { OpenGraphModule(node); return; }
            }
            else
            {
                GUI.Label(new Rect(x + 276, 410, 54, 31), T("Signal", "信号"), theme.Body);
                DrawSignal(GraphSignal.Data, x + 332, 76);
                DrawSignal(GraphSignal.Condition, x + 412, 98);
            }
        }
        else
        {
            string text = node.Kind == GraphKind.Predicate && node.Predicate != null ? DescribeScriptPredicate(node.Predicate) : GraphKindLabel(node.Kind);
            GUI.Label(new Rect(x, 410, 509 - x, 31), new GUIContent(text, text), theme.Body);
            if (node.Kind == GraphKind.Predicate)
            {
                GUI.SetNextControlName("irs-graph-predicate");
                if (theme.Click(new Rect(517, 412, 127, 27), T("Choose test…", "选择判断条件…")))
                    PickScriptPredicate(node.Predicate, predicate =>
                    {
                        if (predicate.ToScript() != node.Predicate?.ToScript()) EditGraph(() => node.Predicate = predicate);
                    });
            }
        }
        GUI.SetNextControlName("irs-graph-delete");
        if (theme.Click(new Rect(718, 412, 87, 27), T("Delete", "删除积木"))) DeleteGraphSelection();

        void DrawSignal(GraphSignal signal, float left, float width)
        {
            GUI.SetNextControlName("irs-graph-signal-" + signal);
            if (theme.Click(new Rect(left, 412, width, 27), GraphSignalLabel(signal), selected: node.Signal == signal) && node.Signal != signal)
                EditGraph(() => node.Signal = signal);
        }
    }
}
