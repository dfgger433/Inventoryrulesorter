using System;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

/// <summary>Exercises explicit bindings, data selection and text routing in the editable block graph.</summary>
[TestClass]
public sealed class BlockGraphBindingTests
{
    private static GraphNode Add(BlockGraph graph, GraphKind kind) => graph.Add(kind, 0, 0);

    private static void Wire(GraphNode from, GraphNode to, int output = 0, int input = 0) =>
        to.Graph.Connect(from.Id, output, to.Id, input);

    private static DynamicTagCondition Compile(BlockGraph graph) => new(BlockGraphCompiler.Build(graph));

    [TestMethod]
    public void NewBlocksStartUnboundWithOnlyTheirDeclaredPorts()
    {
        var graph = new BlockGraph();
        var data = GraphSignal.Data;
        var text = GraphSignal.Text;
        void Check(GraphKind kind, GraphSignal[] inputs, params GraphSignal[] outputs)
        {
            var node = Add(graph, kind);
            Assert.IsFalse(node.AllItems);
            Assert.IsNull(node.Predicate);
            Assert.IsNull(node.Text);
            CollectionAssert.AreEqual(inputs, node.Inputs.Select(p => p.Signal).ToArray());
            CollectionAssert.AreEqual(outputs, node.Outputs.Select(p => p.Signal).ToArray());
            CollectionAssert.AreEqual(Enumerable.Range(0, inputs.Length).ToArray(), node.Inputs.Select(p => p.Id).ToArray());
            CollectionAssert.AreEqual(Enumerable.Range(0, outputs.Length).ToArray(), node.Outputs.Select(p => p.Id).ToArray());
        }
        Check(GraphKind.Source, Array.Empty<GraphSignal>(), data);
        Check(GraphKind.Condition, new[] { data }, data);
        Check(GraphKind.Branch, new[] { data, data }, data, data);
        Check(GraphKind.Regex, new[] { data, text, data }, data);
        Check(GraphKind.Text, Array.Empty<GraphSignal>(), data);
        Assert.AreEqual(0, graph.Edges.Count);
        Assert.ThrowsExactly<ArgumentException>(() => Add(new BlockGraph(true), GraphKind.Source));
    }

    [TestMethod]
    public void BothBranchOutputsHonorTheIncomingSelection()
    {
        var graph = new BlockGraph();
        var source = Add(graph, GraphKind.Source);
        source.Predicate = new ScriptPredicate("tag", "selected");
        var branch = Add(graph, GraphKind.Branch);
        branch.Predicate = new ScriptPredicate("tag", "split");
        Wire(source, branch);
        var include = Add(graph, GraphKind.Include);
        for (int port = 0; port < 2; port++)
        {
            Wire(branch, include, output: port);
            var condition = Compile(graph);
            foreach (bool present in new[] { false, true })
                foreach (bool split in new[] { false, true })
                    Assert.AreEqual(present && split == (port == 0),
                        condition.Evaluate(key => key == "tag:selected" ? present : split));
        }
    }

    [TestMethod]
    public void ModuleConditionFiltersOnlyItemsOnItsDataInput()
    {
        var graph = new BlockGraph();
        var source = Add(graph, GraphKind.Source);
        source.Predicate = new ScriptPredicate("tag", "stock");
        var module = Add(graph, GraphKind.Module);
        var body = module.Body!;
        var inlet = Add(body, GraphKind.Inlet);
        var filter = Add(body, GraphKind.Condition);
        var outlet = Add(body, GraphKind.Outlet);
        filter.Predicate = new ScriptPredicate("tag", "metal");
        Wire(inlet, filter);
        Wire(filter, outlet);
        Wire(source, module, input: inlet.Id);
        Wire(module, Add(graph, GraphKind.Include), output: outlet.Id);
        var compiled = Compile(graph);
        Assert.IsFalse(compiled.Evaluate(key => key == "tag:metal"));
        Assert.IsFalse(compiled.Evaluate(key => key == "tag:stock"));
        Assert.IsTrue(compiled.Evaluate(_ => true));
    }

    [TestMethod]
    public void BranchGroupInputSplitsMembershipAndCombinesWithAPredicate()
    {
        var graph = new BlockGraph();
        var source = Add(graph, GraphKind.Source);
        source.AllItems = true;
        var ids = Add(graph, GraphKind.Text);
        ids.Text = "ore";
        var branch = Add(graph, GraphKind.Branch);
        var include = Add(graph, GraphKind.Include);
        var exclude = Add(graph, GraphKind.Exclude);
        Wire(source, branch);
        Wire(ids, branch, input: 1);
        Wire(branch, include);
        Wire(branch, exclude, output: 1);
        Assert.AreEqual("return textIds(\"ore\");", Compile(graph).Script);

        branch.Predicate = new ScriptPredicate("tag", "metal");
        var combined = Compile(graph);
        bool Matches(bool metal, bool listed) => combined.Evaluate(key =>
            key == "tag:metal" ? metal : key.StartsWith("textIds:") && listed);
        Assert.IsTrue(Matches(true, true));
        Assert.IsFalse(Matches(true, false));
        Assert.IsFalse(Matches(false, true));
        Assert.IsFalse(Matches(false, false));
    }

    [TestMethod]
    public void BranchLogicChoosesHowThePredicateAndGroupCombine()
    {
        var graph = new BlockGraph();
        var source = Add(graph, GraphKind.Source);
        source.AllItems = true;
        var ids = Add(graph, GraphKind.Text);
        ids.Text = "ore";
        var branch = Add(graph, GraphKind.Branch);
        branch.Predicate = new ScriptPredicate("tag", "metal");
        var include = Add(graph, GraphKind.Include);
        var exclude = Add(graph, GraphKind.Exclude);
        Wire(source, branch);
        Wire(ids, branch, input: 1);
        Wire(branch, include);
        Wire(branch, exclude, output: 1);
        bool Matches(bool metal, bool listed) => Compile(graph).Evaluate(key =>
            key == "tag:metal" ? metal : key.StartsWith("textIds:") && listed);

        Assert.IsTrue(Matches(true, true));
        Assert.IsFalse(Matches(true, false));
        Assert.IsFalse(Matches(false, true));

        branch.Logic = BranchMode.Or;
        Assert.IsTrue(Matches(true, false));
        Assert.IsTrue(Matches(false, true));
        Assert.IsFalse(Matches(false, false));

        branch.Logic = BranchMode.Not;
        Assert.IsTrue(Matches(true, false));
        Assert.IsFalse(Matches(false, false));
        Assert.IsFalse(Matches(true, true));

        branch.Predicate = null;
        Assert.IsTrue(Matches(false, false));
        Assert.IsFalse(Matches(false, true));
    }

    [TestMethod]
    public void EqualityAndConditionalBlocksUseJavaScriptOperators()
    {
        GraphNode Predicate(BlockGraph graph, string tag)
        {
            var node = graph.Add(GraphKind.Predicate, 0, 0);
            node.Predicate = new ScriptPredicate("tag", tag);
            return node;
        }

        var equalityGraph = new BlockGraph();
        var left = Predicate(equalityGraph, "left");
        var right = Predicate(equalityGraph, "right");
        var equal = equalityGraph.Add(GraphKind.Equal, 0, 0);
        Wire(left, equal, 0);
        Wire(right, equal, 0, 1);
        Wire(equal, equalityGraph.Add(GraphKind.Include, 0, 0));
        var equality = Compile(equalityGraph);
        Assert.AreEqual("return (tag(\"left\") === tag(\"right\"));", equality.Script);
        Assert.IsTrue(equality.Evaluate(_ => true));
        Assert.IsTrue(equality.Evaluate(_ => false));
        Assert.IsFalse(equality.Evaluate(key => key == "tag:left"));

        var inequalityGraph = new BlockGraph();
        var inequalityLeft = Predicate(inequalityGraph, "left");
        var inequalityRight = Predicate(inequalityGraph, "right");
        var notEqual = inequalityGraph.Add(GraphKind.NotEqual, 0, 0);
        Wire(inequalityLeft, notEqual, 0);
        Wire(inequalityRight, notEqual, 0, 1);
        Wire(notEqual, inequalityGraph.Add(GraphKind.Include, 0, 0));
        var inequality = Compile(inequalityGraph);
        Assert.AreEqual("return (tag(\"left\") !== tag(\"right\"));", inequality.Script);
        Assert.IsFalse(inequality.Evaluate(_ => true));
        Assert.IsTrue(inequality.Evaluate(key => key == "tag:left"));

        var ternaryGraph = new BlockGraph();
        var test = Predicate(ternaryGraph, "test");
        var yes = Predicate(ternaryGraph, "yes");
        var no = Predicate(ternaryGraph, "no");
        var ternary = ternaryGraph.Add(GraphKind.Ternary, 0, 0);
        Wire(test, ternary, 0, 0);
        Wire(yes, ternary, 0, 1);
        Wire(no, ternary, 0, 2);
        Wire(ternary, ternaryGraph.Add(GraphKind.Include, 0, 0));
        var conditional = Compile(ternaryGraph);
        Assert.AreEqual("return (tag(\"test\") ? tag(\"yes\") : tag(\"no\"));", conditional.Script);
        Assert.IsTrue(conditional.Evaluate(key => key == "tag:test" ? true : key == "tag:yes"));
        Assert.IsTrue(conditional.Evaluate(key => key == "tag:test" ? false : key == "tag:no"));
    }

    [TestMethod]
    public void ConnectedRoutesRequireBindingsAndUnconnectedDraftsDoNot()
    {
        var graph = new BlockGraph();
        var source = Add(graph, GraphKind.Source);
        var include = Add(graph, GraphKind.Include);
        var condition = Add(graph, GraphKind.Condition);
        var branch = Add(graph, GraphKind.Branch);
        Wire(source, include);
        void Missing(GraphNode node) => StringAssert.Contains(
            Assert.ThrowsExactly<ArgumentException>(() => Compile(graph)).Message, $"{node.Kind} #{node.Id}");
        Missing(source);
        source.AllItems = true;
        Assert.IsTrue(Compile(graph).Evaluate(_ => false));
        Wire(source, condition);
        Wire(condition, include);
        Missing(condition);
        Wire(source, branch);
        Wire(branch, include, output: 1);
        Missing(branch);
    }

    [TestMethod]
    [DataRow("return true;")]
    [DataRow("return false;")]
    [DataRow("return !false;")]
    [DataRow("return tag('blue');")]
    [DataRow("return !tag('blue');")]
    [DataRow("return !!tag('blue');")]
    public void ImportedSimpleScriptsUseEditableBlocksAndKeepTheirResults(string script)
    {
        Assert.IsTrue(BlockGraphCompiler.TryImportExpression(script, out var graph));
        Assert.IsTrue(graph.Nodes.Single(n => n.Kind == GraphKind.Source).AllItems);
        Assert.IsTrue(graph.Nodes.All(n => n.Kind is GraphKind.Source or GraphKind.Branch or GraphKind.Include or GraphKind.Exclude));
        var expected = new DynamicTagCondition(script);
        var imported = Compile(graph);
        foreach (bool matches in new[] { false, true })
            Assert.AreEqual(expected.Evaluate(_ => matches), imported.Evaluate(_ => matches));
    }

    [TestMethod]
    public void TextModulePortsPreserveLinesUntilRegexFiltersThem()
    {
        var graph = new BlockGraph();
        var text = Add(graph, GraphKind.Text);
        text.Text = "  ore \r\nore\nunused";
        var module = Add(graph, GraphKind.Module);
        var body = module.Body!;
        var inlet = Add(body, GraphKind.Inlet);
        var outlet = Add(body, GraphKind.Outlet);
        inlet.Signal = outlet.Signal = GraphSignal.Text;
        Wire(inlet, outlet);
        Wire(text, module, input: inlet.Id);
        var regex = Add(graph, GraphKind.Regex);
        var pattern = Add(graph, GraphKind.Text);
        pattern.Text = "^  ore $";
        Wire(module, regex, output: outlet.Id);
        Wire(pattern, regex, input: 1);
        Wire(regex, Add(graph, GraphKind.Include));
        Assert.AreEqual("return textIds(\"  ore \");", Compile(graph).Script);
        var scope = Add(graph, GraphKind.Text);
        scope.Text = "ore\nmetal";
        Wire(scope, regex, input: 2);
        Assert.AreEqual("return (textIds(\"  ore \") && textIds(\"ore\\nmetal\"));", Compile(graph).Script);
    }

    [TestMethod]
    public void TextEnteringDataModulePortsBecomesItemMembership()
    {
        var graph = new BlockGraph();
        var ids = Add(graph, GraphKind.Text);
        ids.Text = "metal\nore";
        var module = Add(graph, GraphKind.Module);
        var body = module.Body!;
        var inlet = Add(body, GraphKind.Inlet);
        var outlet = Add(body, GraphKind.Outlet);
        Wire(inlet, outlet);
        Wire(ids, module, input: inlet.Id);
        var regex = Add(graph, GraphKind.Regex);
        var pattern = Add(graph, GraphKind.Text);
        pattern.Text = "fast";
        Wire(module, regex, output: outlet.Id);
        Wire(pattern, regex, input: 1);
        Wire(regex, Add(graph, GraphKind.Include));
        Assert.AreEqual("return (textIds(\"metal\\nore\") && regex(\"fast\"));", Compile(graph).Script);
    }

    [TestMethod]
    public void DataRegexConsumesThePatternAndOptionalScope()
    {
        var graph = new BlockGraph();
        var source = Add(graph, GraphKind.Source);
        source.AllItems = true;
        var regex = Add(graph, GraphKind.Regex);
        var pattern = Add(graph, GraphKind.Text);
        Wire(source, regex);
        Wire(regex, Add(graph, GraphKind.Include));
        Assert.IsFalse(graph.CanConnect(source.Id, 0, regex.Id, 1));
        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => Compile(graph)).Message, "Pattern");
        Wire(pattern, regex, input: 1);
        StringAssert.Contains(Assert.ThrowsExactly<ArgumentException>(() => Compile(graph)).Message, $"Text #{pattern.Id}");
        pattern.Text = "[";
        Assert.ThrowsExactly<ArgumentException>(() => BlockGraphCompiler.Build(graph));
        pattern.Text = "^ore";
        Assert.AreEqual("return regex(\"^ore\");", Compile(graph).Script);
        var scope = Add(graph, GraphKind.Source);
        scope.Predicate = new ScriptPredicate("tag", "stock");
        Wire(scope, regex, input: 2);
        Assert.AreEqual("return (regex(\"^ore\") && tag(\"stock\"));", Compile(graph).Script);
    }
}
