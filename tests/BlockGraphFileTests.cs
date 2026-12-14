using System;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

[TestClass]
public sealed class BlockGraphFileTests
{
    [TestMethod]
    public void MovingNodesAndEditingModulePortsSurviveScriptRoundTrip()
    {
        var graph = new BlockGraph();
        var source = graph.Add(GraphKind.Input, 35.5f, -8);
        var module = graph.Add(GraphKind.Module, 250, 50);
        module.Name = "工具 / 工站 \"A\"";
        var body = module.Body!;
        var inlet = body.Add(11, GraphKind.Inlet, 7, 8);
        var outlet = body.Add(27, GraphKind.Outlet, 160, 14);
        inlet.Name = "物品";
        outlet.Name = "传出";
        body.Connect(inlet.Id, 0, outlet.Id, 0);
        var spare = body.Add(30, GraphKind.Inlet, 180, 55);
        spare.Signal = GraphSignal.Condition;
        spare.Name = "可选条件";
        var sink = graph.Add(GraphKind.Include, 500, 80);
        graph.Connect(source.Id, 0, module.Id, inlet.Id);
        graph.Connect(module.Id, outlet.Id, sink.Id, 0);

        string code = BlockGraphCompiler.Build(graph);
        string saved = BlockGraphFile.Pack(graph, code);
        Assert.AreEqual(code, BlockGraphFile.Executable(saved));
        Assert.IsTrue(new DynamicTagCondition(saved).Evaluate(_ => false));
        Assert.IsTrue(BlockGraphFile.TryOpen(saved, out var copy));
        Assert.AreEqual(source.X, copy.Find(source.Id)!.X);
        Assert.AreEqual(source.Y, copy.Find(source.Id)!.Y);
        Assert.AreEqual(module.Name, copy.Find(module.Id)!.Name);
        Assert.AreEqual("传出", copy.Find(module.Id)!.Outputs.Single().Name);
        Assert.AreEqual(GraphSignal.Condition, copy.Find(module.Id)!.Inputs.Single(p => p.Id == 30).Signal);
        Assert.AreEqual(saved, BlockGraphFile.Pack(copy, BlockGraphCompiler.Build(copy)));

        copy.Find(source.Id)!.X += 17;
        string moved = BlockGraphFile.Pack(copy, BlockGraphCompiler.Build(copy));
        Assert.AreEqual(code, BlockGraphFile.Executable(moved));
        Assert.AreNotEqual(saved, moved);
        Assert.IsTrue(BlockGraphFile.TryOpen(moved, out var movedGraph));
        Assert.AreEqual(source.X + 17, movedGraph.Find(source.Id)!.X);
    }

    [TestMethod]
    public void BranchLogicSurvivesTheLayoutRoundTrip()
    {
        var graph = new BlockGraph();
        var source = graph.Add(GraphKind.Source, 10, 10);
        source.AllItems = true;
        var ids = graph.Add(GraphKind.Text, 10, 130);
        ids.Text = "ore";
        var branch = graph.Add(GraphKind.Branch, 240, 10);
        branch.Logic = BranchMode.Not;
        var include = graph.Add(GraphKind.Include, 460, 10);
        graph.Connect(source.Id, 0, branch.Id, 0);
        graph.Connect(ids.Id, 0, branch.Id, 1);
        graph.Connect(branch.Id, 0, include.Id, 0);

        string saved = BlockGraphFile.Pack(graph, BlockGraphCompiler.Build(graph));
        Assert.IsTrue(BlockGraphFile.TryOpen(saved, out var copy));
        Assert.AreEqual(BranchMode.Not, copy.Find(branch.Id)!.Logic);
        Assert.IsFalse(new DynamicTagCondition(saved).Evaluate(_ => true));
        Assert.IsTrue(new DynamicTagCondition(saved).Evaluate(_ => false));
        Assert.IsFalse(new DynamicTagCondition(saved).Evaluate(key => key.StartsWith("textIds:")));
    }

    [TestMethod]
    public void EditedCodeAndDamagedLayoutCannotSilentlyReinstateAnOlderGraph()
    {
        var graph = BlockGraphFile.Starter();
        string code = BlockGraphCompiler.Build(graph);
        string packed = BlockGraphFile.Pack(graph, code);
        string edited = "return true;" + packed.Substring(code.Length);
        Assert.IsTrue(new DynamicTagCondition(edited).Evaluate(_ => false));
        Assert.IsFalse(BlockGraphFile.TryOpen(edited, out _));
        Assert.IsTrue(BlockGraphCompiler.TryImportExpression(BlockGraphFile.Executable(edited), out var fromText));
        Assert.IsTrue(new DynamicTagCondition(BlockGraphCompiler.Build(fromText)).Evaluate(_ => false));
        Assert.IsFalse(BlockGraphFile.TryOpen(code + "\n// @irs-graph-v1 ***", out _));
        Assert.IsFalse(BlockGraphFile.TryOpen("return false;", out _));
    }

    [TestMethod]
    public void SavingGraphApiConditionsPersistsOnlyTheStaticTagMembership()
    {
        var graph = BlockGraphFile.Starter();
        var module = graph.Add(GraphKind.Module, 701, -15);
        module.Body!.Add(GraphKind.Inlet, 32, 10).Name = "主输入";
        var condition = new DynamicTagCondition(BlockGraphFile.Pack(graph, BlockGraphCompiler.Build(graph)));
        var profile = new SortProfile(new[] { new SortRule(new[] { new RuleGroup("Result", condition) }, displayName: "My rule") },
            new[] { new CustomTag("My tag", new[] { "machete" }, condition) });
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "graph-" + Guid.NewGuid().ToString("N"));
        try
        {
            ProfileStore.Save(path, profile);
            var restored = InventorySortApi.LoadRuleDirectory(path);
            Assert.AreEqual(0, restored.Rules.Count);
            Assert.IsNull(restored.CustomTags.Single().Condition);
            Assert.AreEqual("machete", restored.CustomTags.Single().ItemIds.Single());
            Assert.AreEqual(0, System.IO.Directory.GetFiles(path, "*.js", System.IO.SearchOption.AllDirectories).Length);
            Assert.AreEqual("enabled.json", System.IO.Path.GetFileName(System.IO.Directory.GetFiles(path, "*.json").Single()));
        }
        finally
        {
            if (System.IO.Directory.Exists(path)) System.IO.Directory.Delete(path, true);
        }
    }

    [TestMethod]
    public void EditorMetadataDoesNotUseTheExecutableLengthBudget()
    {
        var graph = BlockGraphFile.Starter();
        for (int i = 0; i < 90; i++)
            graph.Add(GraphKind.Module, i * 12, i * 7).Name = $"模块-{i}-" + new string('x', 120);
        string packed = BlockGraphFile.Pack(graph, BlockGraphCompiler.Build(graph));
        Assert.IsTrue(packed.Length > 16384);
        Assert.IsFalse(new DynamicTagCondition(packed).Evaluate(_ => true));
        Assert.IsTrue(BlockGraphFile.TryOpen(packed, out var restored));
        Assert.AreEqual(graph.Nodes.Count, restored.Nodes.Count);
    }
}
