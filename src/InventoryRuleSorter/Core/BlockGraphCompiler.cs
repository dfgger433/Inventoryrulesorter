#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Acornima;

namespace InventoryRuleSorter;

/// <summary>Compiles a per-item membership graph into the JavaScript subset used by DynamicTagCondition.</summary>
internal static class BlockGraphCompiler
{
    // The graph can contain unfinished work. Every edge must be valid, but only the inputs
    // reachable backwards from a connected terminal (through its selected outlets) need a value.
    internal static string Build(BlockGraph graph)
    {
        if (graph == null) throw new ArgumentNullException(nameof(graph));
        if (graph.IsModule) throw new ArgumentException("A module must be compiled from its calling graph.");
        graph.Validate();
        var root = new Scope(graph);
        Term? includes = null, excludes = null;
        foreach (var node in graph.Nodes)
        {
            if (node.Kind is not (GraphKind.Include or GraphKind.Exclude) || !root.HasInput(node.Id, 0)) continue;
            var value = root.Input(node, 0);
            if (node.Kind == GraphKind.Include) includes = Term.Union(includes, value);
            else excludes = Term.Union(excludes, value);
        }
        if (includes == null && excludes == null)
            throw new ArgumentException("Connect item data to at least one Include or Exclude terminal.");
        var result = includes ?? new Term("false");
        if (includes != null && excludes != null) result = Term.And(includes, Term.Not(excludes));
        return new Emitter().Build(result);
    }

    // Port values are scoped to one call. A module with several used outputs shares its
    // internal computations, while equal node IDs in a different body remain independent.
    private sealed class Scope
    {
        private readonly Dictionary<int, GraphNode> nodes;
        private readonly Dictionary<(int, int), GraphEdge> incoming;
        private readonly Dictionary<(int, int), Term> values = new();
        private readonly Dictionary<int, Scope> modules = new();
        private readonly Func<int, Term>? inlet;

        internal Scope(BlockGraph graph, Func<int, Term>? inlet = null)
        {
            nodes = graph.Nodes.ToDictionary(n => n.Id);
            incoming = graph.Edges.ToDictionary(e => (e.To, e.Input));
            this.inlet = inlet;
        }

        internal bool HasInput(int id, int port) => incoming.ContainsKey((id, port));

        internal Term Input(GraphNode node, int port)
        {
            if (!incoming.TryGetValue((node.Id, port), out var edge))
            {
                var socket = node.Inputs.First(p => p.Id == port);
                throw new ArgumentException($"Connect the '{socket.Name}' input on {node.Kind} #{node.Id}.");
            }
            return Output(nodes[edge.From], edge.Output);
        }

        private Term Output(GraphNode node, int port)
        {
            if (values.TryGetValue((node.Id, port), out var cached)) return cached;
            var value = node.Kind switch
            {
                GraphKind.Input or GraphKind.True => new Term("true"),
                GraphKind.False => new Term("false"),
                GraphKind.Predicate => new Term(node.Predicate?.ToScript() ??
                    throw new ArgumentException($"Select a predicate for block #{node.Id}.")),
                GraphKind.And => new Term("&&", Input(node, 0), Input(node, 1)),
                GraphKind.Or => Term.Union(Input(node, 0), Input(node, 1)),
                GraphKind.Not => Term.Not(Input(node, 0)),
                GraphKind.If => Term.And(Input(node, 0), port == 0 ? Input(node, 1) : Term.Not(Input(node, 1))),
                GraphKind.Inlet => inlet!(node.Id),
                GraphKind.Module => ModuleOutput(node, port),
                _ => throw new ArgumentException($"{node.Kind} #{node.Id} cannot supply an output."),
            };
            values.Add((node.Id, port), value);
            return value;
        }

        private Term ModuleOutput(GraphNode node, int port)
        {
            if (!modules.TryGetValue(node.Id, out var child))
            {
                child = new Scope(node.Body!, id => Input(node, id));
                modules.Add(node.Id, child);
            }
            return child.Input(child.nodes[port], 0);
        }
    }

    // Keep shared expressions as references until their consumers have been counted. In
    // particular a chain of forks and joins never constructs an exponentially large string.
    private sealed class Term
    {
        internal readonly string Symbol;
        internal readonly Term? Left, Right, Alternate;
        internal int Uses, Depth;
        internal string? Local;

        internal Term(string symbol, Term? left = null, Term? right = null, Term? alternate = null)
        {
            Symbol = symbol;
            Left = left;
            Right = right;
            Alternate = alternate;
        }

        internal static Term Not(Term value) => value.Symbol == "!" ? value.Left! : new Term("!", value);
        internal static Term And(Term a, Term b) => a.Symbol == "true" ? b :
            b.Symbol == "true" || a == b ? a : new Term("&&", a, b);

        internal static Term Union(Term? a, Term b)
        {
            if (a == null || a == b) return b;
            // Recover (test && yes) || (!test && no) as one short-circuit conditional.
            // This keeps imported IF expressions within their original token and lookup budgets.
            if (a.Symbol == "&&" && b.Symbol == "&&" &&
                (IsNegationOf(a.Left!, b.Left!) || IsNegationOf(b.Left!, a.Left!)))
                return new Term("?", a.Left, a.Right, b.Right);
            return new Term("||", a, b);
        }

        private static bool IsNegationOf(Term a, Term b) => a.Symbol == "!" && a.Left == b;

        internal void CountUses()
        {
            if (++Uses != 1) return;
            Left?.CountUses();
            Right?.CountUses();
            Alternate?.CountUses();
        }
    }

    private sealed class Emitter
    {
        private const int MaxLength = 16384;
        private readonly StringBuilder script = new();
        private int locals;

        internal string Build(Term result)
        {
            result.CountUses();
            string expression = Render(result);
            script.Append("return ").Append(expression).Append(';');
            CheckLength(script.Length);
            string source = script.ToString();
            // Use the runtime parser's exact token convention, including the end-of-file token.
            int tokens = 0;
            new Parser(new ParserOptions
            {
                EcmaVersion = EcmaVersion.ES2015, AllowReturnOutsideFunction = true,
                OnToken = (in Token _) =>
                {
                    if (++tokens > 512) throw new ArgumentException("The graph exceeds 512 JavaScript tokens.");
                },
            }).ParseScript(source, strict: true);
            return source;
        }

        private string Render(Term value)
        {
            if (value.Local != null) return value.Local;
            string text = value.Symbol;
            value.Depth = 1;
            if (value.Left != null)
            {
                string left = Render(value.Left);
                if (value.Right == null) text = "!" + left;
                else
                {
                    string right = Render(value.Right);
                    text = value.Alternate == null ? $"({left} {value.Symbol} {right})" :
                        $"({left} ? {right} : {Render(value.Alternate)})";
                }
                value.Depth += Math.Max(value.Left.Depth, Math.Max(value.Right?.Depth ?? 0, value.Alternate?.Depth ?? 0));
            }
            CheckLength(text.Length);
            // A local also breaks a long single-use chain before the runtime's 48-level limit.
            if ((value.Uses > 1 && text != "true" && text != "false") || value.Depth >= 40)
            {
                value.Local = "v" + (locals++).ToString(CultureInfo.InvariantCulture);
                script.Append("const ").Append(value.Local).Append(" = ").Append(text).Append(";\n");
                CheckLength(script.Length);
                value.Depth = 1;
                return value.Local;
            }
            return text;
        }

        private static void CheckLength(int length)
        {
            if (length >= MaxLength) throw new ArgumentException($"Generated JavaScript must be shorter than {MaxLength} characters.");
        }
    }

    internal static bool TryImportExpression(string? source, out BlockGraph graph)
    {
        graph = new BlockGraph();
        if (!ScriptBlock.TryImport(source, out var root)) return false;
        try
        {
            var importer = new Importer();
            var candidate = importer.Import(root);
            Build(candidate);
            graph = candidate;
            return true;
        }
        catch (ArgumentException) { return false; }
    }

    private sealed class Importer
    {
        private const float ColumnWidth = 192, RowHeight = 88;
        private readonly BlockGraph graph = new();
        private readonly Dictionary<float, float> nextY = new();

        internal BlockGraph Import(ScriptBlock root)
        {
            var condition = Condition(root);
            var input = graph.Add(GraphKind.Input, condition.X, 16);
            var branch = graph.Add(GraphKind.If, condition.X + ColumnWidth, (condition.Y + input.Y) / 2);
            var include = graph.Add(GraphKind.Include, branch.X + ColumnWidth, branch.Y - RowHeight / 2);
            var exclude = graph.Add(GraphKind.Exclude, include.X, include.Y + RowHeight);
            graph.Connect(input.Id, 0, branch.Id, 0);
            graph.Connect(condition.Id, 0, branch.Id, 1);
            graph.Connect(branch.Id, 0, include.Id, 0);
            graph.Connect(branch.Id, 1, exclude.Id, 0);
            return graph;
        }

        private GraphNode Condition(ScriptBlock block)
        {
            if (block.Kind == ScriptBlockKind.If)
            {
                var test = Condition(block.ChildAt(0));
                var yes = Add(GraphKind.And, test, Condition(block.ChildAt(1)));
                var no = Add(GraphKind.And, Add(GraphKind.Not, test), Condition(block.ChildAt(2)));
                return Add(GraphKind.Or, yes, no);
            }
            var kind = block.Kind switch
            {
                ScriptBlockKind.And => GraphKind.And, ScriptBlockKind.Or => GraphKind.Or,
                ScriptBlockKind.Not => GraphKind.Not, ScriptBlockKind.True => GraphKind.True,
                ScriptBlockKind.False => GraphKind.False, ScriptBlockKind.Predicate => GraphKind.Predicate,
                _ => throw new ArgumentException("Unknown legacy script block."),
            };
            var inputs = new GraphNode[block.ChildCount];
            for (int i = 0; i < inputs.Length; i++) inputs[i] = Condition(block.ChildAt(i));
            var node = Add(kind, inputs);
            if (kind == GraphKind.Predicate) node.Predicate = block.Predicate;
            return node;
        }

        private GraphNode Add(GraphKind kind, params GraphNode[] inputs)
        {
            float x = inputs.Length == 0 ? 16 : inputs.Max(n => n.X) + ColumnWidth;
            float y = inputs.Length == 0 ? 16 + RowHeight : inputs.Average(n => n.Y);
            if (nextY.TryGetValue(x, out var available)) y = Math.Max(y, available);
            nextY[x] = y + RowHeight;
            var node = graph.Add(kind, x, y);
            for (int i = 0; i < inputs.Length; i++) graph.Connect(inputs[i].Id, 0, node.Id, i);
            return node;
        }
    }
}
