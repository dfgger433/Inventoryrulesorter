#nullable enable

using System;

namespace InventoryRuleSorter;

/// <summary>Builds an inventory membership graph with editable layout and typed module ports.</summary>
/// <remarks>Node IDs belong to the builder that returned them. A module exposes the IDs of its body’s
/// inlets and outlets as port numbers on the parent node. Compile the outermost builder after wiring it.</remarks>
public sealed class RuleGraphV1
{
    /// <summary>Identifies a built-in block with fixed ports. Numeric values are part of the V1 API.</summary>
    public enum Block
    {
        /// <summary>Supplies the current item on data output 0 in the root graph.</summary>
        Input = 1,
        /// <summary>Includes items reaching data input 0 in the root graph.</summary>
        Include = 2,
        /// <summary>Excludes items reaching data input 0 in the root graph. Exclusion takes precedence.</summary>
        Exclude = 3,
        /// <summary>Routes data input 0 according to condition input 1. Outputs 0 and 1 are the true and false paths.</summary>
        If = 4,
        /// <summary>Supplies true on condition output 0.</summary>
        True = 5,
        /// <summary>Supplies false on condition output 0.</summary>
        False = 6,
        /// <summary>Combines condition inputs 0 and 1 by logical conjunction on output 0.</summary>
        And = 7,
        /// <summary>Combines condition inputs 0 and 1 by logical disjunction on output 0.</summary>
        Or = 8,
        /// <summary>Negates condition input 0 on output 0.</summary>
        Not = 9,
        /// <summary>Supplies all items, or a bound subset, on data output 0 in the root graph.</summary>
        Source = 10,
        /// <summary>Passes data input 0 only for items matching the bound condition.</summary>
        Condition = 11,
        /// <summary>Routes data input 0 to outputs 0 and 1 according to the condition at input 1.</summary>
        Branch = 12,
        /// <summary>Supplies static item IDs, one per line, on data output 0. Text inputs read the raw text.</summary>
        Text = 13,
        /// <summary>Filters data or text input 0 with the pattern at text input 1, optionally scoped by data input 2.</summary>
        Regex = 14,
        /// <summary>Passes when condition inputs 0 and 1 are equal (strict equality).</summary>
        Equal = 15,
        /// <summary>Passes when condition inputs 0 and 1 differ (strict inequality).</summary>
        NotEqual = 16,
        /// <summary>Selects condition input 1 or 2 by condition input 0 (ternary conditional).</summary>
        Conditional = 17,
    }

    /// <summary>Identifies the type of a module port. Numeric values are part of the V1 API.</summary>
    public enum Signal
    {
        /// <summary>A stream carrying the current item when the path is active.</summary>
        Data = 1,
        /// <summary>A boolean test for the current item.</summary>
        Condition = 2,
        /// <summary>Literal text. Text inputs preserve it; data inputs read it as static item IDs.</summary>
        Text = 3,
    }

    /// <summary>How an IF block combines its optional in-card predicate with the condition input.</summary>
    public enum BranchLogic
    {
        /// <summary>Pass items that satisfy both the predicate and the condition input.</summary>
        And = 1,
        /// <summary>Pass items that satisfy either the predicate or the condition input.</summary>
        Or = 2,
        /// <summary>Pass items that satisfy the predicate but not the condition input; one operand inverts.</summary>
        Not = 3,
    }

    private readonly BlockGraph graph;

    /// <summary>Creates an empty root graph.</summary>
    public RuleGraphV1() : this(new BlockGraph()) { }

    private RuleGraphV1(BlockGraph graph) => this.graph = graph;

    /// <summary>Adds a built-in block to this graph.</summary>
    /// <param name="kind">The type of block to create.</param>
    /// <param name="x">Horizontal position in this graph’s canvas coordinates.</param>
    /// <param name="y">Vertical position in this graph’s canvas coordinates.</param>
    /// <returns>The new node ID in this graph.</returns>
    public int Add(Block kind, float x = 0, float y = 0) => graph.Add(kind switch
    {
        Block.Input => GraphKind.Input,
        Block.Include => GraphKind.Include,
        Block.Exclude => GraphKind.Exclude,
        Block.If => GraphKind.If,
        Block.True => GraphKind.True,
        Block.False => GraphKind.False,
        Block.And => GraphKind.And,
        Block.Or => GraphKind.Or,
        Block.Not => GraphKind.Not,
        Block.Source => GraphKind.Source,
        Block.Condition => GraphKind.Condition,
        Block.Branch => GraphKind.Branch,
        Block.Text => GraphKind.Text,
        Block.Regex => GraphKind.Regex,
        Block.Equal => GraphKind.Equal,
        Block.NotEqual => GraphKind.NotEqual,
        Block.Conditional => GraphKind.Ternary,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    }, x, y).Id;

    /// <summary>Adds an item source with no binding. Bind it before compiling.</summary>
    /// <param name="x">Horizontal canvas position.</param>
    /// <param name="y">Vertical canvas position.</param>
    /// <returns>The new node ID in this graph.</returns>
    public int AddSource(float x = 0, float y = 0) => Add(Block.Source, x, y);

    /// <summary>Adds a text module holding literal lines. Its data output is a static ID group.</summary>
    /// <param name="text">The exact text, including spaces and line breaks. An empty string matches no IDs.</param>
    /// <param name="x">Horizontal canvas position.</param>
    /// <param name="y">Vertical canvas position.</param>
    /// <returns>The new node ID in this graph.</returns>
    public int AddText(string text, float x = 0, float y = 0)
    {
        if (text == null) throw new ArgumentNullException(nameof(text));
        var node = graph.Add(GraphKind.Text, x, y);
        node.Text = text;
        return node.Id;
    }

    /// <summary>Adds a regex module. Wire content into input 0 and its pattern into input 1.</summary>
    /// <param name="x">Horizontal canvas position.</param>
    /// <param name="y">Vertical canvas position.</param>
    /// <returns>The new node ID in this graph.</returns>
    public int AddRegex(float x = 0, float y = 0) => Add(Block.Regex, x, y);

    /// <summary>Binds a source to all items, passing every item it receives.</summary>
    /// <param name="node">A node created by <see cref="AddSource"/> in this graph.</param>
    public void BindCurrentItem(int node)
    {
        var target = Find(node);
        if (target.Kind != GraphKind.Source)
            throw new ArgumentException("Only a source block can bind all items.", nameof(node));
        target.AllItems = true;
        target.Predicate = null;
    }

    /// <summary>Binds a source, condition or branch block to a built-in condition.</summary>
    /// <param name="node">A node created in this graph that accepts a condition.</param>
    /// <param name="function">A built-in name such as <c>tag</c>, <c>matches</c> or <c>hasQuality</c>.</param>
    /// <param name="first">The first literal argument, or an empty string for a zero-argument predicate.</param>
    /// <param name="second">The second literal argument for a two-argument predicate.</param>
    public void BindPredicate(int node, string function, string first = "", string second = "")
    {
        var predicate = new ScriptPredicate(function, first, second);
        var target = Find(node);
        if (target.Kind is not (GraphKind.Source or GraphKind.Condition or GraphKind.Branch or GraphKind.Predicate))
            throw new ArgumentException("Only a source, condition or branch block accepts a condition.", nameof(node));
        target.Predicate = predicate;
        target.AllItems = false;
    }

    private GraphNode Find(int node) => graph.Find(node) ??
        throw new ArgumentException("The node does not belong to this graph.", nameof(node));

    /// <summary>Adds a built-in JavaScript predicate with condition output 0.</summary>
    /// <param name="function">A built-in name such as <c>tag</c>, <c>matches</c> or <c>hasQuality</c>.</param>
    /// <param name="first">The first literal argument, or an empty string for a zero-argument predicate.</param>
    /// <param name="second">The second literal argument for a two-argument predicate.</param>
    /// <param name="x">Horizontal canvas position.</param>
    /// <param name="y">Vertical canvas position.</param>
    /// <returns>The new node ID in this graph.</returns>
    public int AddPredicate(string function, string first = "", string second = "", float x = 0, float y = 0)
    {
        var predicate = new ScriptPredicate(function, first, second);
        var node = graph.Add(GraphKind.Predicate, x, y);
        node.Predicate = predicate;
        return node.Id;
    }

    /// <summary>Adds a module and opens its empty body for construction.</summary>
    /// <param name="name">The module’s editor label.</param>
    /// <param name="body">A builder for nodes and connections inside this module.</param>
    /// <param name="x">Horizontal position of the module on its parent canvas.</param>
    /// <param name="y">Vertical position of the module on its parent canvas.</param>
    /// <returns>The module node ID in this graph.</returns>
    public int AddModule(string name, out RuleGraphV1 body, float x = 0, float y = 0)
    {
        if (name == null) throw new ArgumentNullException(nameof(name));
        var node = graph.Add(GraphKind.Module, x, y);
        node.Name = name;
        body = new RuleGraphV1(node.Body!);
        return node.Id;
    }

    /// <summary>Adds an input to this module. Inside the body, its signal leaves through output 0.</summary>
    /// <param name="name">The port’s editor label.</param>
    /// <param name="signal">The accepted signal type.</param>
    /// <param name="x">Horizontal position inside the module.</param>
    /// <param name="y">Vertical position inside the module.</param>
    /// <returns>The inlet node ID, also used as the module’s input port number in the parent.</returns>
    public int AddInlet(string name, Signal signal, float x = 0, float y = 0) =>
        AddPort(GraphKind.Inlet, name, signal, x, y);

    /// <summary>Adds an output to this module. Inside the body, wire the signal to input 0.</summary>
    /// <param name="name">The port’s editor label.</param>
    /// <param name="signal">The supplied signal type.</param>
    /// <param name="x">Horizontal position inside the module.</param>
    /// <param name="y">Vertical position inside the module.</param>
    /// <returns>The outlet node ID, also used as the module’s output port number in the parent.</returns>
    public int AddOutlet(string name, Signal signal, float x = 0, float y = 0) =>
        AddPort(GraphKind.Outlet, name, signal, x, y);

    private int AddPort(GraphKind kind, string name, Signal signal, float x, float y)
    {
        if (name == null) throw new ArgumentNullException(nameof(name));
        var portType = signal switch
        {
            Signal.Data => GraphSignal.Data,
            Signal.Condition => GraphSignal.Condition,
            Signal.Text => GraphSignal.Text,
            _ => throw new ArgumentOutOfRangeException(nameof(signal)),
        };
        var node = graph.Add(kind, x, y);
        node.Name = name;
        node.Signal = portType;
        return node.Id;
    }

    /// <summary>Selects how an IF block combines its optional in-card predicate with the condition input.</summary>
    /// <param name="node">A node created with <see cref="Block.Branch"/> in this graph.</param>
    /// <param name="logic">The combination mode. The default is <see cref="BranchLogic.And"/>.</param>
    public void SetBranchLogic(int node, BranchLogic logic)
    {
        var target = Find(node);
        if (target.Kind != GraphKind.Branch)
            throw new ArgumentException("Only an IF (Branch) block has a logic mode.", nameof(node));
        target.Logic = logic switch
        {
            BranchLogic.And => BranchMode.And,
            BranchLogic.Or => BranchMode.Or,
            BranchLogic.Not => BranchMode.Not,
            _ => throw new ArgumentOutOfRangeException(nameof(logic)),
        };
    }

    /// <summary>Connects matching ports in this graph. A valid connection replaces the input’s previous wire.</summary>
    /// <param name="from">Source node ID.</param>
    /// <param name="output">Source output port number.</param>
    /// <param name="to">Destination node ID.</param>
    /// <param name="input">Destination input port number.</param>
    public void Connect(int from, int output, int to, int input) => graph.Connect(from, output, to, input);

    /// <summary>Compiles the root graph and attaches its editor layout as JavaScript metadata.</summary>
    /// <returns>A JavaScript function body suitable for a group or custom tag.</returns>
    public string BuildScript() => BlockGraphFile.Pack(graph, BlockGraphCompiler.Build(graph));

    /// <summary>Compiles the root graph for use in a group or custom tag.</summary>
    /// <returns>An immutable condition whose source retains the graph layout.</returns>
    public DynamicTagCondition BuildCondition() => new DynamicTagCondition(BuildScript());

    /// <summary>Creates a sorting rule containing one graph-backed membership group.</summary>
    /// <param name="groupName">The nonblank label for the group.</param>
    /// <param name="displayName">The optional display name of the sorting rule.</param>
    /// <param name="descending">The direction passed to the group sorting rule.</param>
    /// <returns>An immutable group rule whose condition retains the graph layout.</returns>
    public SortRule BuildRule(string groupName, string? displayName = null, bool descending = false) =>
        new SortRule(new[] { new RuleGroup(groupName, BuildCondition()) }, descending, displayName);
}
