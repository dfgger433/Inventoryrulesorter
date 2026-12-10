#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace InventoryRuleSorter;

internal sealed partial class RuleEditor
{
    private static readonly Rect PaletteViewport = new(16, 79, 124, 323);
    private static readonly Rect GraphViewport = new(148, 79, 664, 323);
    private const float GraphCardWidth = 152, GraphExpandedWidth = 224, GraphHeaderHeight = 24, GraphPortPitch = 21;
    private const float PaletteButtonWidth = 108, PaletteButtonHeight = 26, PalettePitch = 30;
    private static readonly GraphKind[] RootPalette = { GraphKind.Source, GraphKind.Predicate, GraphKind.And, GraphKind.Or, GraphKind.Not, GraphKind.Text, GraphKind.Regex, GraphKind.Include, GraphKind.Exclude, GraphKind.Module, GraphKind.True, GraphKind.False, GraphKind.Equal, GraphKind.NotEqual, GraphKind.Ternary };
    private static readonly GraphKind[] ModulePalette = { GraphKind.Inlet, GraphKind.Outlet, GraphKind.Predicate, GraphKind.And, GraphKind.Or, GraphKind.Not, GraphKind.Text, GraphKind.Regex, GraphKind.Module, GraphKind.True, GraphKind.False, GraphKind.Equal, GraphKind.NotEqual, GraphKind.Ternary };
    private enum GraphGesture { None, Move, Pan, Wire, Palette }

    private BlockGraph blockGraph = null!;
    private readonly List<(GraphNode Module, Vector2 ParentPan, HashSet<int> ParentExpanded)> graphTrail = new();
    private HashSet<int> graphExpanded = new();
    private BlockGraph CanvasGraph => graphTrail.Count == 0 ? blockGraph : graphTrail[graphTrail.Count - 1].Module.Body!;
    private readonly List<(string Snapshot, bool WasChanged)> graphUndo = new();
    private GraphNode? graphSelection, graphTyping;
    private bool graphMoveRecorded;
    private int? graphPort;
    private bool graphOutput;
    private Vector2 graphPan, graphGrabPoint, graphGrabOrigin;
    private float graphPaletteScroll;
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
        graphExpanded.Clear();
        graphUndo.Clear();
        graphPan = Vector2.zero;
        graphPaletteScroll = 0;
        SelectGraphNode(null);
    }

    private bool BackInGraphCanvas()
    {
        if (graphGesture != GraphGesture.None) { ReleaseGraphGesture(); return true; }
        if (graphTrail.Count == 0) return false;
        var previous = graphTrail[graphTrail.Count - 1];
        graphTrail.RemoveAt(graphTrail.Count - 1);
        graphPan = previous.ParentPan;
        graphExpanded = previous.ParentExpanded;
        SelectGraphNode(previous.Module);
        builderError = null;
        return true;
    }

    private void OpenGraphModule(GraphNode module)
    {
        ReleaseGraphGesture();
        graphTrail.Add((module, graphPan, graphExpanded));
        graphExpanded = new HashSet<int>();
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
    private void SelectGraphNode(GraphNode? node) { graphSelection = node; graphPort = null; graphTyping = null; }
    private void MarkGraphChanged() { BlockGraphChanged = true; builderError = null; }

    private void RecordGraphUndo(string snapshot)
    {
        if (graphUndo.Count == 32) graphUndo.RemoveAt(0);
        graphUndo.Add((snapshot, BlockGraphChanged));
        graphTyping = null;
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
                graphExpanded = frame.ParentExpanded;
                break;
            }
            graphTrail[i] = (module, frame.ParentPan, frame.ParentExpanded);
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
        DrawGraphPalette(palette);
        GUI.BeginGroup(GraphViewport);
        try { DrawGraphContents(cursor - GraphViewport.position); }
        finally { GUI.EndGroup(); }
        DrawGraphInspector();
    }

    private void DrawGraphPalette(GraphKind[] palette)
    {
        theme.Surface(PaletteViewport, "well", theme.Well);
        EditorTheme.Fill(new Rect(PaletteViewport.xMax - 1, PaletteViewport.y, 1, PaletteViewport.height), theme.Edge);
        float maxScroll = Mathf.Max(0, palette.Length * PalettePitch + 8 - PaletteViewport.height);
        graphPaletteScroll = Mathf.Clamp(graphPaletteScroll, 0, maxScroll);
        if (maxScroll > 0)
        {
            float track = PaletteViewport.height - 8;
            float thumb = Mathf.Max(24, track * PaletteViewport.height / (palette.Length * PalettePitch + 8));
            float travel = track - thumb;
            EditorTheme.Fill(new Rect(PaletteViewport.xMax - 6, PaletteViewport.y + 4, 3, track), theme.Edge);
            EditorTheme.Fill(new Rect(PaletteViewport.xMax - 6, PaletteViewport.y + 4 + travel * graphPaletteScroll / maxScroll, 3, thumb), theme.Body.normal.textColor);
        }
        for (int i = 0; i < palette.Length; i++)
        {
            GraphKind kind = palette[i];
            Rect rect = GraphPaletteRect(i);
            if (rect.yMax < PaletteViewport.y || rect.y > PaletteViewport.yMax) continue;
            GUI.SetNextControlName("irs-graph-add-" + kind);
            if (theme.Click(rect, GraphKindLabel(kind), selected: graphGesture == GraphGesture.Palette && graphPaletteKind == kind,
                    tooltip: T("Click to add, or drag onto the canvas.", "点击添加，或拖到画布上。")))
                AddGraphNode(kind);
        }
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

    private Rect GraphPaletteRect(int index) =>
        new(20, 83 + index * PalettePitch - graphPaletteScroll, PaletteButtonWidth, PaletteButtonHeight);

    private static readonly ScriptPredicate FluidPreset = new ScriptPredicate("matches", "HasLiquid", "true");
    private static bool IsFluidPreset(GraphNode node) => !node.AllItems && node.Predicate != null &&
        node.Predicate.Function == FluidPreset.Function && node.Predicate.First == FluidPreset.First &&
        node.Predicate.Second == FluidPreset.Second;

    private static bool HasGraphBinding(GraphKind kind) => kind is GraphKind.Source or GraphKind.Condition or GraphKind.Branch or GraphKind.Predicate;
    private static bool BranchGroupConnected(GraphNode node) => node.Kind == GraphKind.Branch &&
        node.Graph.Edges.Exists(edge => edge.To == node.Id && edge.Input == 1);

    private static float GraphMenuHeight(GraphNode node) => node.Kind switch
    {
        GraphKind.Source => 109,
        GraphKind.Text => 114,
        GraphKind.Branch => 73,
        GraphKind.Condition or GraphKind.Predicate or GraphKind.Module => 53,
        GraphKind.Regex => 60,
        _ => 23
    };

    private static float GraphPortsHeight(GraphNode node) => GraphHeaderHeight + Math.Max(node.Inputs.Count, node.Outputs.Count) * GraphPortPitch;

    private float GraphWidth(GraphNode node) => graphExpanded.Contains(node.Id) ? GraphExpandedWidth : GraphCardWidth;

    private Rect GraphCard(GraphNode node)
    {
        bool expanded = graphExpanded.Contains(node.Id);
        float details = expanded ? GraphMenuHeight(node) : HasGraphBinding(node.Kind) || node.Kind is GraphKind.Text or GraphKind.Module ? 20 : 0;
        return new Rect(node.X, node.Y, GraphWidth(node), GraphPortsHeight(node) + details + 5);
    }

    private static Rect GraphFoldRect(Rect card) => new(card.xMax - 25, card.y + 2, 23, GraphHeaderHeight - 3);

    private Vector2 GraphSocket(GraphNode node, bool output, int index) =>
        new(node.X + (output ? GraphWidth(node) - 7 : 7), node.Y + GraphHeaderHeight + 12 + index * GraphPortPitch);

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
        output = world.x >= GraphCard(hit).center.x;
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
        bool editingText = graphSelection?.Kind == GraphKind.Text && GUI.GetNameOfFocusedControl() == "irs-graph-text-" + graphSelection.Id;
        if (!editingName && !editingText) graphTyping = null;
        if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Z && (evt.control || evt.command) && !evt.shift && !editingName && (!editingText || graphTyping != null) && graphUndo.Count > 0)
        {
            UndoGraphEdit();
            evt.Use();
            return;
        }
        if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Delete && graphSelection != null && !editingName && !editingText)
        {
            if (graphPort.HasValue) DisconnectGraphPort();
            else DeleteGraphSelection();
            evt.Use();
            return;
        }
        if (evt.type == EventType.ScrollWheel && PaletteViewport.Contains(cursor))
        {
            float maxScroll = Mathf.Max(0, palette.Length * PalettePitch + 8 - PaletteViewport.height);
            graphPaletteScroll = Mathf.Clamp(graphPaletteScroll - evt.delta.y * 20, 0, maxScroll);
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
                if (!PaletteViewport.Contains(cursor) || !GraphPaletteRect(i).Contains(cursor)) continue;
                graphPaletteKind = palette[i];
                BeginGraphGesture(GraphGesture.Palette, evt, control, cursor);
                return;
            }
        }
        if (!GraphViewport.Contains(cursor) || evt.button > 2) return;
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
        // IMGUI owns clicks in the card menu, including text selection and its mouse capture.
        if (evt.button == 0 && (GraphFoldRect(GraphCard(hit)).Contains(world) ||
            (graphExpanded.Contains(hit.Id) && world.y >= hit.Y + GraphPortsHeight(hit))))
        {
            if (hit != graphSelection) SelectGraphNode(hit);
            graphPort = null;
            return;
        }
        GUI.FocusControl(null);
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
            else if (delta.sqrMagnitude > 9) builderError = T("Drop the wire on a compatible input socket.", "请将连线拖到兼容的输入端口。");
        }
        else if (released && graphGesture == GraphGesture.Palette)
        {
            var kind = graphPaletteKind;
            ReleaseGraphGesture();
            if (GraphViewport.Contains(cursor)) AddGraphNode(kind, cursor - GraphViewport.position - graphPan - new Vector2(GraphCardWidth / 2, GraphHeaderHeight / 2));
            else if (GraphPaletteRect(Array.IndexOf(palette, kind)).Contains(cursor)) AddGraphNode(kind);
        }
        if (released) ReleaseGraphGesture();
        evt.Use();
    }

    private string ConnectionError(ArgumentException error) => error.Message switch
    {
        string text when text.StartsWith("Cannot connect a ", StringComparison.Ordinal) => T(error.Message, "端口类型不兼容。文本可接文本或数据，其他输出只能接同类输入。"),
        "This connection would create a cycle." => T(error.Message, "这条连线会形成循环。请将输出连到下游积木。"),
        _ => T(error.Message, "无法连接。" + error.Message)
    };

    private Vector2 FreeGraphPosition(GraphNode added)
    {
        var size = GraphCard(added).size + new Vector2(8, 8);
        for (int row = 0; row < 3; row++)
        for (int column = 0; column < 4; column++)
        {
            Vector2 candidate = new Vector2(18 + column * 194, 15 + row * 94) - graphPan;
            var area = new Rect(candidate, size);
            if (!CanvasGraph.Nodes.Exists(node => node != added && area.Overlaps(GraphCard(node)))) return candidate;
        }
        return new Vector2(135 + CanvasGraph.Nodes.Count % 9 * 16, 65 + CanvasGraph.Nodes.Count % 6 * 15) - graphPan;
    }

    private void AddGraphNode(GraphKind kind, Vector2? position = null)
    {
        try
        {
            EditGraph(() =>
            {
                var node = CanvasGraph.Add(kind, 0, 0);
                graphExpanded.Remove(node.Id);
                var point = position ?? FreeGraphPosition(node);
                node.X = point.x;
                node.Y = point.y;
                if (kind is GraphKind.Module or GraphKind.Inlet or GraphKind.Outlet)
                    node.Name = GraphKindLabel(kind) + " " + node.Id;
                SelectGraphNode(node);
            });
        }
        catch (ArgumentException ex) { builderError = ex.Message; }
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
        bool repaint = Event.current.type == EventType.Repaint;
        if (repaint)
        {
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
            if (CanvasGraph.Nodes.Count == 0)
                GUI.Label(new Rect(18, 10, GraphViewport.width - 36, 38), graphTrail.Count == 0
                    ? T("Add an input or text block to start.", "添加输入或文本积木以开始。")
                    : T("Add inlets and outlets to define this module’s ports.", "添加输入接口和输出接口，定义模块的端口。"), theme.Hint);
        }
        // Allocate controls in paint order on every pass. Only the front card inside the viewport receives a press.
        var evt = Event.current;
        bool pressed = evt.type == EventType.MouseDown;
        try
        {
            if (pressed) evt.type = EventType.Ignore;
            foreach (var node in CanvasGraph.Nodes) if (node != graphSelection) DrawGraphCard(node);
            if (pressed && new Rect(Vector2.zero, GraphViewport.size).Contains(cursor)) evt.type = EventType.MouseDown;
            if (graphSelection != null) DrawGraphCard(graphSelection);
        }
        finally { if (pressed && evt.type == EventType.Ignore) evt.type = EventType.MouseDown; }
        if (!repaint) return;
        if (graphGesture == GraphGesture.Wire && graphSelection != null && graphPort.HasValue)
        {
            int start = GraphPortIndex(graphSelection, true, graphPort.Value);
            if (start < 0) return;
            var target = GraphHit(cursor - graphPan, out bool output, out int index);
            Color color = GraphSignalColor(graphSelection.Outputs[start].Signal);
            string hint = GraphPortHint(graphSelection, true, start, graphSelection.Outputs[start]);
            if (target != null && index >= 0 && !output)
            {
                var input = target.Inputs[index];
                bool valid = CanvasGraph.CanConnect(graphSelection.Id, graphPort.Value, target.Id, input.Id);
                if (!valid) color = theme.Error.normal.textColor;
                hint = valid ? GraphPortHint(target, false, index, input) : T("Cannot connect here", "无法连接到此端口");
                cursor = GraphSocket(target, false, index) + graphPan;
                EditorTheme.Fill(new Rect(cursor.x - 6, cursor.y - 6, 12, 12), color);
            }
            DrawGraphWire(GraphSocket(graphSelection, true, start) + graphPan, cursor, color);
            GUI.Label(new Rect(Vector2.zero, GraphViewport.size), new GUIContent("", hint), GUIStyle.none);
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

    private Color GraphSignalColor(GraphSignal signal) => signal switch
    {
        GraphSignal.Condition => theme.Accent,
        GraphSignal.Text => Color.Lerp(new Color32(162, 107, 183, 255), theme.Body.normal.textColor, 0.32f),
        _ => Color.Lerp(new Color32(37, 139, 142, 255), theme.Body.normal.textColor, 0.44f)
    };

    private void DrawGraphCard(GraphNode node)
    {
        Rect card = GraphCard(node);
        card.position += graphPan;
        if (!card.Overlaps(new Rect(Vector2.zero, GraphViewport.size))) return;
        EditorTheme.Fill(card, node == graphSelection ? theme.Accent : theme.Edge);
        EditorTheme.Fill(new Rect(card.x + 2, card.y + 2, card.width - 4, card.height - 4), theme.Panel);
        EditorTheme.Fill(new Rect(card.x + 2, card.y + 2, card.width - 4, GraphHeaderHeight - 2), theme.Header);
        string title = GraphTitle(node);
        GUI.Label(new Rect(card.x + 8, card.y, card.width - 34, GraphHeaderHeight), new GUIContent(title, title), theme.Body);
        bool expanded = graphExpanded.Contains(node.Id);
        if (GraphCardButton(node, "fold", GraphFoldRect(card), expanded ? "▾" : "▸", tooltip: expanded ? T("Collapse card", "折叠卡片") : T("Expand card", "展开卡片")))
        {
            if (expanded) graphExpanded.Remove(node.Id);
            else graphExpanded.Add(node.Id);
            GUI.FocusControl(null);
            return;
        }
        if (Event.current.type == EventType.Repaint)
        {
            var inputs = node.Inputs;
            var outputs = node.Outputs;
            DrawSide(false, inputs, outputs.Count);
            DrawSide(true, outputs, inputs.Count);
        }
        var content = new Rect(card.x + 7, card.y + GraphPortsHeight(node), card.width - 14, card.height - GraphPortsHeight(node) - 5);
        if (expanded)
        {
            EditorTheme.Fill(new Rect(card.x + 2, content.y, card.width - 4, 1), theme.Edge);
            DrawGraphMenu(node, content);
        }
        else if (HasGraphBinding(node.Kind) || node.Kind is GraphKind.Text or GraphKind.Module) DrawGraphSummary(content, GraphBindingLabel(node));

        void DrawSide(bool output, IReadOnlyList<GraphPort> ports, int otherCount)
        {
            for (int i = 0; i < ports.Count; i++)
            {
                var port = ports[i];
                Vector2 p = GraphSocket(node, output, i) + graphPan;
                if (p.y < -10 || p.y > GraphViewport.height + 10) continue;
                float w = otherCount <= i ? card.width - 36 : card.width / 2 - 16;
                string text = GraphPortLabel(node, output, i, port);
                GUI.Label(new Rect(output ? p.x - 8 - w : p.x + 8, p.y - 10, w, 20), new GUIContent(text, GraphPortHint(node, output, i, port)), output ? graphRightLabel! : graphLeftLabel!);
                bool selected = graphSelection == node && graphPort == port.Id && graphOutput == output;
                if (selected) EditorTheme.Fill(new Rect(p.x - 6, p.y - 6, 12, 12), theme.Body.normal.textColor);
                EditorTheme.Fill(new Rect(p.x - 4, p.y - 4, 8, 8), GraphSignalColor(port.Signal));
                if (!output) EditorTheme.Fill(new Rect(p.x - 2, p.y - 2, 4, 4), theme.Panel);
            }
        }
    }

    // A button can extend past the group boundary. Release still clears its hot control when dropped outside.
    private bool GraphCardButton(GraphNode node, string action, Rect rect, string label, bool selected = false, bool enabled = true, string? tooltip = null)
    {
        GUI.SetNextControlName("irs-graph-" + action + "-" + node.Id);
        bool activated = theme.Click(rect, label, selected: selected, enabled: enabled, tooltip: tooltip);
        return activated && (Event.current.rawType != EventType.MouseUp || new Rect(Vector2.zero, GraphViewport.size).Contains(Event.current.mousePosition));
    }

    private void DrawGraphSummary(Rect rect, string text) => GUI.Label(rect, new GUIContent(text, text), graphLeftLabel!);

    private void LogicButton(GraphNode node, BranchMode mode, string action, Rect rect, string label)
    {
        string tooltip = mode switch
        {
            BranchMode.Or => T("Condition or group.", "满足判断条件或属于数据组。"),
            BranchMode.Not => T("Condition without the group; with only one side, it inverts.", "满足判断条件且不属于数据组；只有一侧输入时取反。"),
            _ => T("Condition and group.", "满足判断条件且属于数据组。"),
        };
        if (GraphCardButton(node, action, rect, label, selected: node.Logic == mode, tooltip: tooltip) && node.Logic != mode)
            EditGraph(() => node.Logic = mode);
    }

    private string BranchModeLabel(BranchMode mode) => mode switch
    {
        BranchMode.Or => T("OR", "或"), BranchMode.Not => T("NOT", "非"), _ => T("AND", "与")
    };

    private string GraphBindingLabel(GraphNode node)
    {
        if (node.Kind == GraphKind.Module) return ModuleSignature(node);
        if (node.Kind == GraphKind.Text) return string.IsNullOrEmpty(node.Text) ? T("No text bound", "尚未填写文本") : T("Text", "文本") + " · " + node.Text!.Length;
        if (node.Kind == GraphKind.Source)
        {
            if (node.Preset == InputPreset.Everything) return T("All items + fluids", "全部物品 + 流体");
            if (node.AllItems) return T("All items", "全部物品");
            if (IsFluidPreset(node)) return T("Fluids", "流体");
            if (node.Predicate != null) return DescribeScriptPredicate(node.Predicate);
            return T("No data bound", "尚未绑定数据");
        }
        if (node.Kind == GraphKind.Branch)
        {
            string body = node.Predicate != null ? DescribeScriptPredicate(node.Predicate)
                : BranchGroupConnected(node) ? T("Condition", "条件") : T("No condition connected", "尚未连接条件");
            return body + " · " + BranchModeLabel(node.Logic);
        }
        if (node.Predicate != null) return DescribeScriptPredicate(node.Predicate);
        return T("No condition selected", "尚未选择条件");
    }

    private string ModuleSignature(GraphNode node)
    {
        string inputs = string.Join(", ", node.Inputs.Select(port => port.Name));
        string outputs = string.Join(", ", node.Outputs.Select(port => port.Name));
        return GraphTitle(node) + "(" + inputs + ") → " + outputs;
    }

    private void DrawGraphMenu(GraphNode node, Rect area)
    {
        float x = area.x, y = area.y + 3, w = area.width;
        Rect summary = new(x + 1, y, w - 2, 20);
        if (HasGraphBinding(node.Kind))
        {
            DrawGraphSummary(summary, GraphBindingLabel(node));
            y += 22;
            if (node.Kind == GraphKind.Source)
            {
                float half = (w - 4) / 2;
                bool allItems = node.AllItems && node.Preset != InputPreset.Everything;
                if (GraphCardButton(node, "all", new Rect(x, y, half, 24), T("All items", "全部物品"),
                        selected: allItems, tooltip: T("Every item passes this input without a filter.", "不筛选，全部物品都从该输入通过。")) && !allItems)
                    EditGraph(() => { node.AllItems = true; node.Predicate = null; node.Preset = InputPreset.AllItems; });
                if (GraphCardButton(node, "fluids", new Rect(x + half + 4, y, half, 24), T("Fluids", "流体"),
                        selected: IsFluidPreset(node), tooltip: T("Items that currently contain liquid.", "当前装有液体的物品。")) && !IsFluidPreset(node))
                    EditGraph(() => { node.AllItems = false; node.Predicate = FluidPreset; node.Preset = InputPreset.Fluids; });
                y += 28;
                bool everything = node.AllItems && node.Preset == InputPreset.Everything;
                if (GraphCardButton(node, "everything", new Rect(x, y, w, 24), T("All items + fluids", "全部物品 + 流体"),
                        selected: everything, tooltip: T("Everything, including items with or without liquid.", "全部物品，包含装有或不装液体的物品。")) && !everything)
                    EditGraph(() => { node.AllItems = true; node.Predicate = null; node.Preset = InputPreset.Everything; });
                y += 28;
            }
            if (node.Kind == GraphKind.Branch)
            {
                DrawGraphSummary(new Rect(x, y, w, 20), BranchGroupConnected(node)
                    ? T("Condition connected", "条件已连接")
                    : T("Connect text or data as condition", "条件：接文本或数据"));
                y += 20;
                float third = (w - 8) / 3;
                LogicButton(node, BranchMode.And, "logic-and", new Rect(x, y, third, 24), T("AND", "与"));
                LogicButton(node, BranchMode.Or, "logic-or", new Rect(x + third + 4, y, third, 24), T("OR", "或"));
                LogicButton(node, BranchMode.Not, "logic-not", new Rect(x + (third + 4) * 2, y, third, 24), T("NOT", "非"));
                y += 28;
            }
            else
            {
                string choose = node.Kind == GraphKind.Source ? T("Choose subset…", "选择数据子集…") : T("Choose condition…", "选择判断条件…");
                if (GraphCardButton(node, "choose", new Rect(x, y, w - 62, 24), choose))
                    PickScriptPredicate(node.Predicate, predicate =>
                    {
                        if (node.AllItems || predicate.ToScript() != node.Predicate?.ToScript())
                            EditGraph(() => { node.AllItems = false; node.Predicate = predicate; node.Preset = InputPreset.None; });
                    });
                if (GraphCardButton(node, "clear", new Rect(x + w - 58, y, 58, 24), T("Clear", "清除"), enabled: node.AllItems || node.Predicate != null))
                    EditGraph(() => { node.AllItems = false; node.Predicate = null; node.Preset = InputPreset.None; });
            }
        }
        else if (node.Kind == GraphKind.Text)
        {
            DrawGraphSummary(summary, GraphBindingLabel(node));
            GUI.SetNextControlName("irs-graph-text-" + node.Id);
            string original = node.Text ?? "";
            string edited = GUI.TextArea(new Rect(x, y + 22, w, 60), original, theme.TextArea);
            if (edited != original)
            {
                BeginGraphTyping(node);
                node.Text = edited.Length == 0 ? null : edited;
            }
            if (GraphCardButton(node, "clear", new Rect(x + w - 58, y + 86, 58, 24), T("Clear", "清除"), enabled: !string.IsNullOrEmpty(node.Text)))
            {
                EditGraph(() => node.Text = null);
                GUI.FocusControl(null);
            }
        }
        else if (node.Kind == GraphKind.Module)
        {
            DrawGraphSummary(summary, ModuleSignature(node));
            if (GraphCardButton(node, "open", new Rect(x, y + 22, w, 24), T("Edit body ›", "编辑内部 ›"))) OpenGraphModule(node);
        }
        else if (node.Kind == GraphKind.Regex)
        {
            bool Connected(int input) => node.Graph.Edges.Exists(edge => edge.To == node.Id && edge.Input == input);
            DrawGraphSummary(summary, Connected(0) ? T("Content connected", "已连接待筛内容") : T("Connect text or data to Content", "待筛内容：连接文本或数据"));
            DrawGraphSummary(new Rect(x, y + 19, w, 20), Connected(1) ? T("Pattern connected", "已连接正则表达式") : T("Connect a text pattern", "正则表达式：连接文本"));
            DrawGraphSummary(new Rect(x, y + 38, w, 20), Connected(2) ? T("Scope connected", "已连接筛选范围") : T("Scope unrestricted", "未接范围：不限"));
        }
        else
        {
            int connections = 0;
            foreach (var edge in node.Graph.Edges) if (edge.From == node.Id || edge.To == node.Id) connections++;
            DrawGraphSummary(summary, connections == 0 ? T("No connections", "尚未接线") : T("Connections", "连线数") + " · " + connections);
        }
    }

    private void BeginGraphTyping(GraphNode node)
    {
        if (graphTyping != node) RecordGraphUndo(BlockGraphFile.Snapshot(blockGraph));
        graphTyping = node;
        MarkGraphChanged();
    }

    private string GraphTitle(GraphNode node) => node.Kind is GraphKind.Module or GraphKind.Inlet or GraphKind.Outlet && !string.IsNullOrWhiteSpace(node.Name)
        ? node.Name : GraphKindLabel(node.Kind);

    private string GraphPortLabel(GraphNode node, bool output, int index, GraphPort port)
    {
        if (node.Kind == GraphKind.Module) return port.Name;
        if (node.Kind is GraphKind.If or GraphKind.Branch && output) return index == 0 ? T("True", "真") : T("False", "假");
        if (node.Kind == GraphKind.Branch && !output) return index == 0 ? T("Data", "数据") : T("Condition", "条件");
        if (node.Kind is GraphKind.And or GraphKind.Or or GraphKind.Equal or GraphKind.NotEqual && !output) return index == 0 ? "A" : "B";
        if (node.Kind == GraphKind.Ternary && !output) return index switch { 0 => T("Test", "测试"), 1 => T("Then", "则"), _ => T("Else", "否则") };
        if (node.Kind == GraphKind.Regex && !output) return index switch
        {
            0 => T("Content", "待筛内容"), 1 => T("Pattern", "正则表达式"), _ => T("Scope (optional)", "范围（可选）")
        };
        return GraphSignalLabel(port.Signal);
    }

    private string GraphPortHint(GraphNode node, bool output, int index, GraphPort port)
    {
        if (node.Kind == GraphKind.Regex && !output) return index switch
        {
            0 => T("Filter item data or individual lines of text", "筛选物品数据或逐行筛选文本"),
            1 => T("Connect the regular expression as text", "连接写有正则表达式的文本积木"),
            _ => T("Optional scope. Connect data or one item ID per line.", "可选范围，可接数据或每行一个物品 ID 的文本。")
        };
        if (node.Kind == GraphKind.Text) return T("Static item IDs. Can also feed text inputs such as a regex pattern.", "静态物品 ID 数据，也可接入正则表达式等文本输入。");
        if (node.Kind == GraphKind.Branch && !output && index == 1)
            return T("Condition to test: text/static group, data or a condition from another block.", "要判断的条件：文本/静态组、数据或其他积木输出的条件。");
        if (!output && port.Signal == GraphSignal.Data) return T("Accepts data or text", "接受数据或文本");
        if (output && port.Signal == GraphSignal.Text) return T("Connect to text or data inputs", "可接文本或数据输入");
        return GraphPortLabel(node, output, index, port) + " · " + GraphSignalLabel(port.Signal);
    }

    private string GraphSignalLabel(GraphSignal signal) => signal switch
    {
        GraphSignal.Data => T("Data", "数据"), GraphSignal.Text => T("Text", "文本"), _ => T("Condition", "条件")
    };
    private string GraphKindLabel(GraphKind kind) => kind switch
    {
        GraphKind.Source or GraphKind.Input => T("Input", "输入"), GraphKind.Include => T("Include", "包含"), GraphKind.Exclude => T("Exclude", "不包含"),
        GraphKind.Predicate => T("Condition", "条件"), GraphKind.True => T("True", "真"), GraphKind.False => T("False", "假"),
        GraphKind.And => T("AND", "且"), GraphKind.Or => T("OR", "或"), GraphKind.Not => T("NOT", "非"), GraphKind.Branch or GraphKind.If => T("IF", "如果"),
        GraphKind.Equal => T("Equals", "相等"), GraphKind.NotEqual => T("Not equals", "不等"), GraphKind.Ternary => T("Conditional", "三元条件"),
        GraphKind.Condition => T("Condition", "条件"), GraphKind.Text => T("Text", "文本"), GraphKind.Regex => T("Regex", "正则"),
        GraphKind.Inlet => T("Inlet", "输入接口"), GraphKind.Outlet => T("Outlet", "输出接口"), _ => T("Module", "模块")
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
            string text = GraphTitle(node) + "  /  " + direction + "  ·  " + GraphPortLabel(node, graphOutput, index, p) + "  (" + GraphSignalLabel(p.Signal) + ")";
            GUI.Label(new Rect(x, 409, 511 - x, 32), new GUIContent(text, text), theme.Body);
            GUI.SetNextControlName("irs-graph-disconnect");
            if (theme.Click(new Rect(517, 412, 127, 27), graphOutput ? T("Disconnect output", "断开输出连线") : T("Disconnect input", "断开输入连线"), enabled: CanvasGraph.Edges.Exists(MatchesGraphPort)))
                DisconnectGraphPort();
        }
        else if (node.Kind is GraphKind.Module or GraphKind.Inlet or GraphKind.Outlet)
        {
            GUI.Label(new Rect(x, 410, 48, 31), T("Name", "名称"), theme.Body);
            GUI.SetNextControlName("irs-graph-name");
            string name = GUI.TextField(new Rect(x + 47, 412, node.IsBoundary ? 170 : 220, 27), node.Name, theme.TextField);
            if (name != node.Name)
            {
                BeginGraphTyping(node);
                node.Name = name;
            }
            if (node.Kind == GraphKind.Module)
            {
                GUI.SetNextControlName("irs-graph-body");
                if (theme.Click(new Rect(x + 276, 412, 127, 27), T("Edit body ›", "编辑内部 ›"))) { OpenGraphModule(node); return; }
            }
            else
            {
                GUI.Label(new Rect(x + 224, 410, 48, 31), T("Signal", "信号"), theme.Body);
                DrawSignal(GraphSignal.Data, x + 272, 62);
                DrawSignal(GraphSignal.Condition, x + 338, 91);
                DrawSignal(GraphSignal.Text, x + 433, 64);
            }
        }
        else
        {
            string text = HasGraphBinding(node.Kind) || node.Kind == GraphKind.Text ? GraphBindingLabel(node) : GraphTitle(node);
            GUI.Label(new Rect(x, 410, 620 - x, 31), new GUIContent(text, text), theme.Body);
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
