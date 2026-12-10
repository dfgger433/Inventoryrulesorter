#nullable enable

using System;
using System.Collections.Generic;

namespace InventoryRuleSorter;

internal enum GraphKind { Input, Include, Exclude, If, Predicate, True, False, And, Or, Not, Module, Inlet, Outlet, Source, Condition, Branch, Text, Regex, Equal, NotEqual, Ternary }
internal enum GraphSignal { Data, Condition, Text }
internal enum BranchMode { And, Or, Not }
internal enum InputPreset { None, AllItems, Fluids, Everything }

internal readonly struct GraphPort
{
    internal GraphPort(int id, string name, GraphSignal signal) => (Id, Name, Signal) = (id, name, signal);
    internal int Id { get; }
    internal string Name { get; }
    internal GraphSignal Signal { get; }
}

internal readonly struct GraphEdge
{
    internal GraphEdge(int from, int output, int to, int input) => (From, Output, To, Input) = (from, output, to, input);
    internal int From { get; }
    internal int Output { get; }
    internal int To { get; }
    internal int Input { get; }
}

internal sealed class GraphNode
{
    private static readonly IReadOnlyList<GraphPort> Empty = Array.Empty<GraphPort>();
    private static readonly IReadOnlyList<GraphPort> Data = Array.AsReadOnly(new[] { new GraphPort(0, "Data", GraphSignal.Data) });
    private static readonly IReadOnlyList<GraphPort> Condition = Array.AsReadOnly(new[] { new GraphPort(0, "Condition", GraphSignal.Condition) });
    private static readonly IReadOnlyList<GraphPort> TextPort = Array.AsReadOnly(new[] { new GraphPort(0, "Text", GraphSignal.Text) });
    private static readonly IReadOnlyList<GraphPort> RegexInputs = Array.AsReadOnly(new[]
        { new GraphPort(0, "Content", GraphSignal.Data), new GraphPort(1, "Pattern", GraphSignal.Text), new GraphPort(2, "Scope", GraphSignal.Data) });
    private static readonly IReadOnlyList<GraphPort> BranchInputs = Array.AsReadOnly(new[]
        { new GraphPort(0, "Data", GraphSignal.Data), new GraphPort(1, "Group", GraphSignal.Data) });
    private static readonly IReadOnlyList<GraphPort> TernaryInputs = Array.AsReadOnly(new[]
        { new GraphPort(0, "Test", GraphSignal.Condition), new GraphPort(1, "Then", GraphSignal.Condition), new GraphPort(2, "Else", GraphSignal.Condition) });
    private static readonly IReadOnlyList<GraphPort> Operands = Array.AsReadOnly(new[]
        { new GraphPort(0, "A", GraphSignal.Condition), new GraphPort(1, "B", GraphSignal.Condition) });
    private static readonly IReadOnlyList<GraphPort> IfInputs = Array.AsReadOnly(new[]
        { new GraphPort(0, "Data", GraphSignal.Data), new GraphPort(1, "Condition", GraphSignal.Condition) });
    private static readonly IReadOnlyList<GraphPort> Branches = Array.AsReadOnly(new[]
        { new GraphPort(0, "True", GraphSignal.Data), new GraphPort(1, "False", GraphSignal.Data) });

    private string name;
    private GraphSignal signal;
    private float x, y;

    internal GraphNode(BlockGraph graph, int id, GraphKind kind, float x, float y)
    {
        Graph = graph;
        Id = id;
        Kind = kind;
        X = x;
        Y = y;
        name = kind.ToString();
        if (kind == GraphKind.Module) Body = new BlockGraph(this);
    }

    internal BlockGraph Graph { get; }
    internal int Id { get; }
    internal GraphKind Kind { get; }
    internal float X { get => x; set => x = Coordinate(value); }
    internal float Y { get => y; set => y = Coordinate(value); }
    internal string Name { get => name; set => name = value ?? throw new ArgumentNullException(nameof(value)); }
    internal ScriptPredicate? Predicate { get; set; }
    internal BranchMode Logic { get; set; } = BranchMode.And;
    internal InputPreset Preset { get; set; } = InputPreset.None;
    internal bool AllItems { get; set; }
    internal string? Text { get; set; }
    internal BlockGraph? Body { get; }

    internal GraphSignal Signal
    {
        get => signal;
        set
        {
            if (value is not (GraphSignal.Data or GraphSignal.Condition or GraphSignal.Text)) throw new ArgumentException("Unknown graph signal.");
            if (signal == value) return;
            signal = value;
            if (IsBoundary && Graph.Find(Id) == this) Graph.DisconnectNode(this);
        }
    }

    internal bool IsBoundary => Kind is GraphKind.Inlet or GraphKind.Outlet;

    private IReadOnlyList<GraphPort> BoundaryPort => Signal switch
    {
        GraphSignal.Text => TextPort,
        GraphSignal.Condition => Condition,
        _ => Data,
    };

    internal IReadOnlyList<GraphPort> Inputs => Kind switch
    {
        GraphKind.Include or GraphKind.Exclude or GraphKind.Condition => Data,
        GraphKind.Branch => BranchInputs,
        GraphKind.Regex => RegexInputs,
        GraphKind.Ternary => TernaryInputs,
        GraphKind.If => IfInputs,
        GraphKind.And or GraphKind.Or or GraphKind.Equal or GraphKind.NotEqual => Operands,
        GraphKind.Not => Condition,
        GraphKind.Outlet => BoundaryPort,
        GraphKind.Module => Body!.Project(GraphKind.Inlet),
        _ => Empty,
    };

    internal IReadOnlyList<GraphPort> Outputs => Kind switch
    {
        GraphKind.Input or GraphKind.Source or GraphKind.Condition or GraphKind.Regex or GraphKind.Text => Data,
        GraphKind.If or GraphKind.Branch => Branches,
        GraphKind.Predicate or GraphKind.True or GraphKind.False or GraphKind.And or GraphKind.Or or GraphKind.Not or
            GraphKind.Equal or GraphKind.NotEqual or GraphKind.Ternary => Condition,
        GraphKind.Inlet => BoundaryPort,
        GraphKind.Module => Body!.Project(GraphKind.Outlet),
        _ => Empty,
    };

    private static float Coordinate(float value) => float.IsNaN(value) || float.IsInfinity(value)
        ? throw new ArgumentException("Node coordinates must be finite.") : value;
}

/// <summary>A directed acyclic graph with a single source per input. A module owns a separate graph and ID space.</summary>
internal sealed class BlockGraph
{
    internal const int MaxNodes = 256;
    internal const int MaxDepth = 8;
    private GraphNode? parentModule;
    private int nextId = 1;

    internal BlockGraph(bool isModule = false) => IsModule = isModule;
    internal BlockGraph(GraphNode parentModule) : this(true) => this.parentModule = parentModule;
    internal bool IsModule { get; }
    internal List<GraphNode> Nodes { get; } = new();
    internal List<GraphEdge> Edges { get; } = new();

    internal GraphNode? Find(int id)
    {
        foreach (GraphNode node in Nodes)
            if (node.Id == id) return node;
        return null;
    }

    internal bool Contains(int id) => Find(id) != null;

    internal GraphNode Add(GraphKind kind, float x, float y)
    {
        int id = nextId;
        while (Contains(id)) id = Successor(id);
        return Add(id, kind, x, y);
    }

    internal GraphNode Add(int id, GraphKind kind, float x, float y)
    {
        CheckKind(kind);
        if (id < 1 || Contains(id)) throw new ArgumentException("A node needs a unique positive ID within its graph.");
        int depth = 0;
        BlockGraph root = this;
        while (root.parentModule != null) { root = root.parentModule.Graph; depth++; }
        if (kind == GraphKind.Module && depth >= MaxDepth) throw new ArgumentException($"Modules can nest up to {MaxDepth} levels.");
        if (root.CountNodes() >= MaxNodes) throw new ArgumentException($"A graph and its modules can contain up to {MaxNodes} nodes.");

        var node = new GraphNode(this, id, kind, x, y);
        Nodes.Add(node);
        if (id >= nextId) nextId = Successor(id);
        return node;
    }

    private static int Successor(int id) => id == int.MaxValue ? 1 : id + 1;

    private int CountNodes()
    {
        int count = Nodes.Count;
        foreach (GraphNode node in Nodes)
            if (node.Body != null) count += node.Body.CountNodes();
        return count;
    }

    private void CheckKind(GraphKind kind)
    {
        if (kind < GraphKind.Input || kind > GraphKind.Ternary) throw new ArgumentException("Unknown node kind.");
        if (!IsModule && kind is GraphKind.Inlet or GraphKind.Outlet) throw new ArgumentException("Inlets and outlets belong inside a module.");
        if (IsModule && kind is GraphKind.Input or GraphKind.Source or GraphKind.Include or GraphKind.Exclude)
            throw new ArgumentException($"{kind} belongs in the top-level graph.");
    }

    internal void Remove(int id)
    {
        var node = Find(id);
        if (node == null) return;
        DisconnectNode(node);
        Nodes.Remove(node);
        if (node.Body != null) node.Body.parentModule = null;
    }

    internal void Disconnect(int to, int input) => Edges.RemoveAll(edge => edge.To == to && edge.Input == input);

    internal void DisconnectNode(GraphNode node)
    {
        Edges.RemoveAll(edge => edge.From == node.Id || edge.To == node.Id);
        if (parentModule == null || !node.IsBoundary) return;
        var parent = parentModule.Graph;
        if (node.Kind == GraphKind.Inlet) parent.Disconnect(parentModule.Id, node.Id);
        else parent.Edges.RemoveAll(edge => edge.From == parentModule.Id && edge.Output == node.Id);
    }

    // A boundary's node ID identifies its external port even when another port is deleted or the list is reordered.
    internal IReadOnlyList<GraphPort> Project(GraphKind boundary)
    {
        var ports = new List<GraphPort>();
        foreach (GraphNode node in Nodes)
            if (node.Kind == boundary) ports.Add(new GraphPort(node.Id, node.Name, node.Signal));
        return ports;
    }

    internal bool CanConnect(int from, int output, int to, int input) => ConnectionProblem(new GraphEdge(from, output, to, input)) == null;

    internal void Connect(int from, int output, int to, int input)
    {
        var edge = new GraphEdge(from, output, to, input);
        string? problem = ConnectionProblem(edge);
        if (problem != null) throw new ArgumentException(problem);
        int existing = Edges.FindIndex(wire => wire.To == to && wire.Input == input);
        if (existing < 0) Edges.Add(edge);
        else Edges[existing] = edge;
    }

    private string? ConnectionProblem(GraphEdge edge) => PortProblem(edge) ??
        (HasCycle(edge) ? "This connection would create a cycle." : null);

    private string? PortProblem(GraphEdge edge)
    {
        var source = Find(edge.From);
        var target = Find(edge.To);
        if (source == null || target == null) return "Both ends of a wire must belong to this graph.";
        var output = FindPort(source.Outputs, edge.Output);
        if (!output.HasValue) return $"{source.Name} has no output with ID {edge.Output}.";
        var input = FindPort(target.Inputs, edge.Input);
        if (!input.HasValue) return $"{target.Name} has no input with ID {edge.Input}.";
        if (output.Value.Signal == input.Value.Signal) return null;
        // Text stays literal only on text ports. A text output is data first, so the compiler
        // converts it to a static ID group when it reaches a data or condition input.
        if (input.Value.Signal == GraphSignal.Text)
            return output.Value.Signal == GraphSignal.Text || source.Kind == GraphKind.Text ? null
                : $"Cannot connect a {output.Value.Signal} output to a {input.Value.Signal} input.";
        if (output.Value.Signal is GraphSignal.Data or GraphSignal.Condition or GraphSignal.Text) return null;
        return $"Cannot connect a {output.Value.Signal} output to a {input.Value.Signal} input.";
    }

    private static GraphPort? FindPort(IReadOnlyList<GraphPort> ports, int id)
    {
        for (int i = 0; i < ports.Count; i++)
            if (ports[i].Id == id) return ports[i];
        return null;
    }

    // Test the proposed wiring without disturbing the wire currently occupying its destination.
    private bool HasCycle(GraphEdge? replacement = null)
    {
        var outgoing = new Dictionary<int, List<int>>();
        foreach (var edge in Edges)
            if (!(replacement is GraphEdge next && edge.To == next.To && edge.Input == next.Input)) AddArc(edge);
        if (replacement is GraphEdge candidate) AddArc(candidate);
        var active = new HashSet<int>();
        var visited = new HashSet<int>();
        foreach (int source in outgoing.Keys)
            if (Visit(source)) return true;
        return false;

        void AddArc(GraphEdge edge)
        {
            if (!outgoing.TryGetValue(edge.From, out var targets)) outgoing.Add(edge.From, targets = new List<int>());
            targets.Add(edge.To);
        }

        bool Visit(int id)
        {
            if (active.Contains(id)) return true;
            if (!visited.Add(id) || !outgoing.TryGetValue(id, out var targets)) return false;
            active.Add(id);
            foreach (int target in targets)
                if (Visit(target)) return true;
            active.Remove(id);
            return false;
        }
    }

    /// <summary>Discards wires whose nodes, ports or signal types no longer match the edited hierarchy.</summary>
    internal void PruneConnections()
    {
        foreach (var node in Nodes) node.Body?.PruneConnections();
        Edges.RemoveAll(edge => PortProblem(edge) != null);
    }

    /// <summary>Checks the entire stored structure. Disconnected inputs and unconfigured predicates are valid while editing.</summary>
    internal void Validate()
    {
        int total = 0;
        Validate(0, ref total);
    }

    private void Validate(int depth, ref int total)
    {
        if (depth > MaxDepth) throw new ArgumentException($"Modules can nest up to {MaxDepth} levels.");
        if (Nodes.Count > MaxNodes - total) throw new ArgumentException($"A graph and its modules can contain up to {MaxNodes} nodes.");
        total += Nodes.Count;
        var ids = new HashSet<int>();
        foreach (var node in Nodes)
        {
            if (node == null || node.Graph != this || node.Id < 1 || !ids.Add(node.Id))
                throw new ArgumentException("Each node must belong to this graph and have a unique positive ID.");
            CheckKind(node.Kind);
            if (node.Body != null)
            {
                if (node.Body.parentModule != node) throw new ArgumentException("Each module must own its body.");
                node.Body.Validate(depth + 1, ref total);
            }
        }
        var occupied = new HashSet<(int, int)>();
        foreach (var edge in Edges)
        {
            string? problem = PortProblem(edge);
            if (problem != null) throw new ArgumentException(problem);
            if (!occupied.Add((edge.To, edge.Input))) throw new ArgumentException("An input can have only one source.");
        }
        if (HasCycle()) throw new ArgumentException("Graph connections contain a cycle.");
    }
}
