using System;
using System.Collections.Generic;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

/// <summary>Runs membership graphs against the same JavaScript compiler used by the game.</summary>
[TestClass]
public sealed class BlockGraphCompilerTests
{
    private static GraphNode Add(BlockGraph graph, GraphKind kind) => graph.Add(kind, 10, 10);

    private static GraphNode Predicate(BlockGraph graph, string name)
    {
        var node = Add(graph, GraphKind.Predicate);
        node.Predicate = new ScriptPredicate("tag", name);
        return node;
    }

    private static GraphNode Branch(BlockGraph graph, GraphNode data, GraphNode condition)
    {
        var branch = Add(graph, GraphKind.If);
        graph.Connect(data.Id, 0, branch.Id, 0);
        graph.Connect(condition.Id, 0, branch.Id, 1);
        return branch;
    }

    private static void Sink(BlockGraph graph, GraphKind kind, GraphNode value, int output = 0) =>
        graph.Connect(value.Id, output, Add(graph, kind).Id, 0);

    private static GraphNode Boundary(BlockGraph graph, GraphKind kind, GraphSignal signal, string name)
    {
        var node = Add(graph, kind);
        node.Signal = signal;
        node.Name = name;
        return node;
    }

    private static DynamicTagCondition Compile(BlockGraph graph) => new(BlockGraphCompiler.Build(graph));

    /// <summary>Terminals combine across independently wired branches, with exclusion taking precedence.</summary>
    [TestMethod]
    public void IncludesAreUnionedAndAnyActiveExclusionWins()
    {
        var graph = new BlockGraph();
        var input = Add(graph, GraphKind.Input);
        var a = Branch(graph, input, Predicate(graph, "A"));
        var b = Branch(graph, input, Predicate(graph, "B"));
        var c = Branch(graph, input, Predicate(graph, "C"));
        var d = Branch(graph, a, Predicate(graph, "D"));
        Sink(graph, GraphKind.Exclude, c);
        Sink(graph, GraphKind.Include, a);
        Sink(graph, GraphKind.Exclude, d);
        Sink(graph, GraphKind.Include, b);

        var compiled = Compile(graph);
        for (int bits = 0; bits < 16; bits++)
        {
            bool Has(int bit) => (bits & (1 << bit)) != 0;
            Assert.AreEqual((Has(0) || Has(1)) && !(Has(2) || (Has(0) && Has(3))),
                compiled.Evaluate(key => Has(key[4] - 'A')), $"Combination {bits}");
        }
    }

    /// <summary>Exclusion alone never admits an item, even when its branch does not receive data.</summary>
    [TestMethod]
    public void ExclusionOnlyHasNoPositiveMembership()
    {
        var graph = new BlockGraph();
        var gate = Branch(graph, Add(graph, GraphKind.Input), Predicate(graph, "remove"));
        Sink(graph, GraphKind.Exclude, gate);
        var compiled = Compile(graph);
        Assert.IsFalse(compiled.Evaluate(_ => false));
        Assert.IsFalse(compiled.Evaluate(_ => true));
    }

    /// <summary>A disconnected terminal or scratch predicate stays editable without creating a runtime dependency.</summary>
    [TestMethod]
    public void DetachedNodesAndUnusedModulePortsArePruned()
    {
        var graph = new BlockGraph();
        Add(graph, GraphKind.Exclude);
        Add(graph, GraphKind.Predicate);
        Add(graph, GraphKind.Not);
        Predicate(graph, "scratch");
        var input = Add(graph, GraphKind.Input);
        var module = Add(graph, GraphKind.Module);
        var body = module.Body!;
        var dataIn = Boundary(body, GraphKind.Inlet, GraphSignal.Data, "items");
        var dataOut = Boundary(body, GraphKind.Outlet, GraphSignal.Data, "same items");
        body.Connect(dataIn.Id, 0, dataOut.Id, 0);
        var unusedIn = Boundary(body, GraphKind.Inlet, GraphSignal.Condition, "unfinished condition");
        var unusedOut = Boundary(body, GraphKind.Outlet, GraphSignal.Condition, "unused condition");
        body.Connect(unusedIn.Id, 0, unusedOut.Id, 0);
        Boundary(body, GraphKind.Outlet, GraphSignal.Data, "unfinished output");
        graph.Connect(input.Id, 0, module.Id, dataIn.Id);
        Sink(graph, GraphKind.Include, module, dataOut.Id);

        var compiled = Compile(graph);
        Assert.AreEqual(0, compiled.References.Count);
        Assert.IsTrue(compiled.Evaluate(key => throw new AssertFailedException(key)));
    }

    /// <summary>Nested modules route both outputs by their boundary IDs and preserve absent item data.</summary>
    [TestMethod]
    public void NestedMultiOutputModulesBindEachCallersPorts()
    {
        var graph = new BlockGraph();
        var selected = Branch(graph, Add(graph, GraphKind.Input), Predicate(graph, "selected"));
        var split = Add(graph, GraphKind.Module);
        var outer = split.Body!;
        var condition = Boundary(outer, GraphKind.Inlet, GraphSignal.Condition, "test");
        var rejected = Boundary(outer, GraphKind.Outlet, GraphSignal.Data, "if false");
        var innerModule = Add(outer, GraphKind.Module);
        var items = Boundary(outer, GraphKind.Inlet, GraphSignal.Data, "items");
        var accepted = Boundary(outer, GraphKind.Outlet, GraphSignal.Data, "if true");

        var inner = innerModule.Body!;
        var yes = Boundary(inner, GraphKind.Outlet, GraphSignal.Data, "yes");
        var innerItems = Boundary(inner, GraphKind.Inlet, GraphSignal.Data, "items");
        var no = Boundary(inner, GraphKind.Outlet, GraphSignal.Data, "no");
        var innerTest = Boundary(inner, GraphKind.Inlet, GraphSignal.Condition, "test");
        var branch = Branch(inner, innerItems, innerTest);
        inner.Connect(branch.Id, 0, yes.Id, 0);
        inner.Connect(branch.Id, 1, no.Id, 0);
        outer.Connect(items.Id, 0, innerModule.Id, innerItems.Id);
        outer.Connect(condition.Id, 0, innerModule.Id, innerTest.Id);
        outer.Connect(innerModule.Id, no.Id, rejected.Id, 0);
        outer.Connect(innerModule.Id, yes.Id, accepted.Id, 0);
        graph.Connect(selected.Id, 0, split.Id, items.Id);
        graph.Connect(Predicate(graph, "exclude").Id, 0, split.Id, condition.Id);
        Sink(graph, GraphKind.Exclude, split, accepted.Id);
        Sink(graph, GraphKind.Include, split, rejected.Id);

        var compiled = Compile(graph);
        for (int bits = 0; bits < 4; bits++)
        {
            bool present = (bits & 1) != 0, exclude = (bits & 2) != 0;
            Assert.AreEqual(present && !exclude, compiled.Evaluate(key => key == "tag:selected" ? present : exclude));
        }
    }

    /// <summary>Dead ends may be drafted, but every dependency of a connected sink must be wired and configured.</summary>
    [TestMethod]
    public void RejectsMissingSinkAndMissingRequiredInputs()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => BlockGraphCompiler.Build(null!));
        var graph = new BlockGraph();
        var terminal = Add(graph, GraphKind.Include);
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(graph));
        var branch = Add(graph, GraphKind.If);
        graph.Connect(branch.Id, 1, terminal.Id, 0);
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(graph));
        graph.Connect(Add(graph, GraphKind.Input).Id, 0, branch.Id, 0);
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(graph));
        graph.Connect(Add(graph, GraphKind.Predicate).Id, 0, branch.Id, 1);
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(graph));

        var module = Add(graph, GraphKind.Module);
        var inlet = Boundary(module.Body!, GraphKind.Inlet, GraphSignal.Condition, "condition in");
        var outlet = Boundary(module.Body!, GraphKind.Outlet, GraphSignal.Condition, "condition out");
        graph.Connect(module.Id, outlet.Id, branch.Id, 1);
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(graph));
        module.Body!.Connect(inlet.Id, 0, outlet.Id, 0);
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(graph));
        graph.Connect(Add(graph, GraphKind.False).Id, 0, module.Id, inlet.Id);
        Assert.IsTrue(Compile(graph).Evaluate(_ => false));
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(module.Body));
    }

    /// <summary>Directly mutated edges cannot smuggle invalid endpoints or a scratch cycle past the compiler.</summary>
    [TestMethod]
    public void RejectsMalformedEdgesEvenOutsideTerminalPaths()
    {
        var graph = new BlockGraph();
        var input = Add(graph, GraphKind.Input);
        Sink(graph, GraphKind.Include, input);
        var a = Add(graph, GraphKind.Not);
        var b = Add(graph, GraphKind.Not);
        var regex = Add(graph, GraphKind.Regex);
        graph.Connect(a.Id, 0, b.Id, 0);
        foreach (var badEdge in new[] { new GraphEdge(b.Id, 0, a.Id, 0), new GraphEdge(999, 0, a.Id, 0),
            new GraphEdge(input.Id, 0, regex.Id, 1), new GraphEdge(b.Id, 25, a.Id, 0) })
        {
            graph.Edges.Add(badEdge);
            Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(graph));
            graph.Edges.Remove(badEdge);
        }
    }

    /// <summary>Legacy branching bodies can be reopened and preserve their truth table through nested conditionals.</summary>
    [TestMethod]
    public void ImportsNestedLegacyConditionalsIncludingGuardAndFallback()
    {
        const string original = "if (tag('A')) return !(tag('B') ? false : tag('C')); return tag('D') && !tag('B');";
        var expected = new DynamicTagCondition(original);
        Assert.IsTrue(BlockGraphCompiler.TryImportExpression(original, out var graph));
        Assert.IsTrue(graph.Nodes.Any(n => n.Kind == GraphKind.Input));
        Assert.IsTrue(graph.Nodes.Any(n => n.Kind == GraphKind.If));
        Assert.IsTrue(graph.Nodes.Any(n => n.Kind == GraphKind.Include));
        Assert.IsTrue(graph.Nodes.Any(n => n.Kind == GraphKind.Exclude));
        var compiled = Compile(graph);
        for (int bits = 0; bits < 16; bits++)
        {
            bool Lookup(string key) => (bits & (1 << (key[4] - 'A'))) != 0;
            Assert.AreEqual(expected.Evaluate(Lookup), compiled.Evaluate(Lookup), $"Combination {bits}");
        }
        Assert.IsFalse(BlockGraphCompiler.TryImportExpression("return true; return false;", out _));
        Assert.IsFalse(BlockGraphCompiler.TryImportExpression("const a = true; return a;", out _));
    }

    /// <summary>A full-size tree of legacy conditionals stays within budget and evaluates only the chosen branches.</summary>
    [TestMethod]
    public void ImportsLegacyTernariesAtTheBlockLimit()
    {
        int leaf = 0;
        string Tree(int branches)
        {
            if (branches == 0) return $"ruleGroup('Tools', 'Group {leaf++}')";
            int children = branches - 1, share = children / 3, extra = children % 3;
            return $"({Tree(share + (extra > 0 ? 1 : 0))} ? {Tree(share + (extra > 1 ? 1 : 0))} : {Tree(share)})";
        }
        string script = "return " + Tree(21) + ";";
        Assert.IsTrue(ScriptBlock.TryImport(script, out var legacy));
        Assert.AreEqual(ScriptBlock.MaxBlocks, legacy.Count);
        Assert.IsTrue(BlockGraphCompiler.TryImportExpression(script, out var graph));
        var original = new DynamicTagCondition(script);
        var imported = Compile(graph);
        var expectedCalls = new List<string>();
        var importedCalls = new List<string>();
        bool expected = original.Evaluate(key => { expectedCalls.Add(key); return key.EndsWith("1"); });
        Assert.AreEqual(expected, imported.Evaluate(key => { importedCalls.Add(key); return key.EndsWith("1"); }));
        CollectionAssert.AreEqual(expectedCalls, importedCalls);
    }

    /// <summary>Repeated forks share their source calculations and remain under the script token budget.</summary>
    [TestMethod]
    public void ForksAndJoinsCompileInLinearSpace()
    {
        var graph = new BlockGraph();
        var value = Predicate(graph, "start");
        var a = Predicate(graph, "A");
        var b = Predicate(graph, "B");
        for (int i = 0; i < 18; i++)
        {
            var first = Add(graph, GraphKind.And);
            var second = Add(graph, GraphKind.And);
            graph.Connect(value.Id, 0, first.Id, 0);
            graph.Connect(a.Id, 0, first.Id, 1);
            graph.Connect(value.Id, 0, second.Id, 0);
            graph.Connect(b.Id, 0, second.Id, 1);
            value = Add(graph, GraphKind.Or);
            graph.Connect(first.Id, 0, value.Id, 0);
            graph.Connect(second.Id, 0, value.Id, 1);
        }
        Sink(graph, GraphKind.Include, Branch(graph, Add(graph, GraphKind.Input), value));
        string source = BlockGraphCompiler.Build(graph);
        Assert.AreEqual(1, source.Split("tag(\"start\")").Length - 1);
        var compiled = new DynamicTagCondition(source);
        Assert.IsTrue(compiled.Evaluate(key => key != "tag:A"));
        Assert.IsFalse(compiled.Evaluate(key => key == "tag:start"));
    }

    /// <summary>Long expressions are segmented to fit runtime nesting and rejected if total code exceeds its limits.</summary>
    [TestMethod]
    public void LongChainsRespectRuntimeDepthTokenAndLengthBudgets()
    {
        var graph = new BlockGraph();
        var condition = Predicate(graph, "item");
        for (int i = 0; i < 100; i++)
        {
            var next = Add(graph, GraphKind.And);
            graph.Connect(condition.Id, 0, next.Id, 0);
            graph.Connect(Predicate(graph, "p" + i).Id, 0, next.Id, 1);
            condition = next;
            if (i == 49)
            {
                var gate = Branch(graph, Add(graph, GraphKind.Input), condition);
                Sink(graph, GraphKind.Include, gate);
                Assert.IsTrue(Compile(graph).Evaluate(_ => true));
            }
        }
        Sink(graph, GraphKind.Exclude, Branch(graph, Add(graph, GraphKind.Input), condition));
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(graph));

        var longName = new BlockGraph();
        var gateWithLongName = Branch(longName, Add(longName, GraphKind.Input), Predicate(longName, new string('x', 16384)));
        Sink(longName, GraphKind.Include, gateWithLongName);
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(longName));
    }
}
