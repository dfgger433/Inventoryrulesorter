using System;
using System.Collections.Generic;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

/// <summary>Exercises graph editing independently of Unity, script generation and persistence.</summary>
[TestClass]
public sealed class BlockGraphModelTests
{
    /// <summary>Fixed and boundary ports have the expected direction, type and local ID.</summary>
    [TestMethod]
    public void NodeKindsExposeOrderedTypedPorts()
    {
        var graph = new BlockGraph();
        void Check(GraphKind kind, GraphSignal[] inputs, GraphSignal[] outputs)
        {
            GraphNode node = graph.Add(kind, 10, -5);
            CheckPorts(node.Inputs, inputs);
            CheckPorts(node.Outputs, outputs);
        }
        var none = Array.Empty<GraphSignal>();
        var data = new[] { GraphSignal.Data };
        var condition = new[] { GraphSignal.Condition };
        Check(GraphKind.Input, none, data);
        Check(GraphKind.Include, data, none);
        Check(GraphKind.Exclude, data, none);
        Check(GraphKind.If, new[] { GraphSignal.Data, GraphSignal.Condition }, new[] { GraphSignal.Data, GraphSignal.Data });
        foreach (GraphKind kind in new[] { GraphKind.Predicate, GraphKind.True, GraphKind.False }) Check(kind, none, condition);
        foreach (GraphKind kind in new[] { GraphKind.And, GraphKind.Or }) Check(kind, new[] { GraphSignal.Condition, GraphSignal.Condition }, condition);
        Check(GraphKind.Not, condition, condition);
        Check(GraphKind.Module, none, none);

        var child = new BlockGraph(true);
        var inlet = child.Add(GraphKind.Inlet, 0, 0);
        var outlet = child.Add(GraphKind.Outlet, 0, 0);
        CheckPorts(inlet.Inputs, none);
        CheckPorts(inlet.Outputs, data);
        CheckPorts(outlet.Inputs, data);
        CheckPorts(outlet.Outputs, none);
        inlet.Signal = outlet.Signal = GraphSignal.Condition;
        CheckPorts(inlet.Outputs, condition);
        CheckPorts(outlet.Inputs, condition);
    }

    private static void CheckPorts(IReadOnlyList<GraphPort> ports, GraphSignal[] signals)
    {
        Assert.AreEqual(signals.Length, ports.Count);
        for (int i = 0; i < ports.Count; i++)
        {
            Assert.AreEqual(i, ports[i].Id);
            Assert.AreEqual(signals[i], ports[i].Signal);
            Assert.IsFalse(string.IsNullOrEmpty(ports[i].Name));
        }
    }

    /// <summary>Connecting checks both directions, both memberships, the signal and transitive cycles before replacing a wire.</summary>
    [TestMethod]
    public void RejectInvalidReplacementsAndAllowFanOut()
    {
        var graph = new BlockGraph();
        GraphNode Add(GraphKind kind) => graph.Add(kind, 0, 0);
        var source = Add(GraphKind.True);
        var replacement = Add(GraphKind.False);
        var first = Add(GraphKind.And);
        var second = Add(GraphKind.Not);
        var third = Add(GraphKind.Or);
        var data = Add(GraphKind.Input);
        var include = Add(GraphKind.Include);
        var regex = Add(GraphKind.Regex);
        graph.Connect(source.Id, 0, first.Id, 0);
        graph.Connect(source.Id, 0, first.Id, 1);
        graph.Connect(first.Id, 0, second.Id, 0);
        graph.Connect(second.Id, 0, third.Id, 1);
        var original = graph.Edges.ToArray();

        void Reject(int from, int output, int to, int input)
        {
            Assert.IsFalse(graph.CanConnect(from, output, to, input));
            Assert.ThrowsExactly<ArgumentException>(() => graph.Connect(from, output, to, input));
            CollectionAssert.AreEqual(original, graph.Edges);
        }
        Reject(data.Id, 0, regex.Id, 1);
        Reject(third.Id, 0, first.Id, 0);
        Reject(first.Id, 0, first.Id, 0);
        Reject(include.Id, 0, first.Id, 0);
        Reject(source.Id, 0, data.Id, 0);
        Reject(999, 0, first.Id, 0);
        Reject(source.Id, 0, 999, 0);
        Reject(source.Id, 1, first.Id, 0);
        Reject(source.Id, 0, first.Id, 2);

        Assert.IsTrue(graph.CanConnect(replacement.Id, 0, first.Id, 0));
        graph.Connect(replacement.Id, 0, first.Id, 0);
        graph.Connect(replacement.Id, 0, first.Id, 0);
        Assert.AreEqual(original.Length, graph.Edges.Count);
        Assert.AreEqual(replacement.Id, graph.Edges[0].From);
        Assert.AreEqual(source.Id, graph.Edges[1].From);
        graph.Disconnect(first.Id, 0);
        graph.Remove(second.Id);
        CollectionAssert.AreEqual(new[] { new GraphEdge(source.Id, 0, first.Id, 1) }, graph.Edges);
        graph.Validate();
    }

    /// <summary>Projected IDs survive edits to sibling nodes, and changing or deleting a boundary disconnects only affected wires.</summary>
    [TestMethod]
    public void ModulePortsFollowBoundariesAndKeepTheirIds()
    {
        var root = new BlockGraph();
        var source = root.Add(GraphKind.Input, 0, 0);
        var positive = root.Add(GraphKind.Include, 0, 0);
        var negative = root.Add(GraphKind.Exclude, 0, 0);
        var module = root.Add(GraphKind.Module, 0, 0);
        var body = module.Body!;
        Assert.IsTrue(body.IsModule);
        Assert.AreEqual(0, body.Nodes.Count);
        var first = body.Add(20, GraphKind.Inlet, 0, 0);
        var second = body.Add(8, GraphKind.Inlet, 0, 0);
        var firstOut = body.Add(30, GraphKind.Outlet, 0, 0);
        var secondOut = body.Add(5, GraphKind.Outlet, 0, 0);
        first.Name = second.Name = "Value";
        root.Connect(source.Id, 0, module.Id, first.Id);
        root.Connect(source.Id, 0, module.Id, second.Id);
        root.Connect(module.Id, firstOut.Id, positive.Id, 0);
        root.Connect(module.Id, secondOut.Id, negative.Id, 0);
        body.Connect(first.Id, 0, firstOut.Id, 0);
        body.Connect(second.Id, 0, secondOut.Id, 0);

        body.Nodes.Reverse();
        second.Name = "remaining input";
        CollectionAssert.AreEqual(new[] { second.Id, first.Id }, module.Inputs.Select(p => p.Id).ToArray());
        CollectionAssert.AreEqual(new[] { secondOut.Id, firstOut.Id }, module.Outputs.Select(p => p.Id).ToArray());
        Assert.AreEqual(second.Name, module.Inputs[0].Name);
        root.Validate();
        Assert.AreEqual(4, root.Edges.Count);
        Assert.AreEqual(2, body.Edges.Count);

        first.Signal = GraphSignal.Condition;
        Assert.AreEqual(GraphSignal.Condition, module.Inputs[1].Signal);
        Assert.AreEqual(3, root.Edges.Count);
        Assert.AreEqual(1, body.Edges.Count);
        Assert.IsTrue(root.CanConnect(source.Id, 0, module.Id, first.Id));
        secondOut.Signal = GraphSignal.Condition;
        Assert.AreEqual(2, root.Edges.Count);
        Assert.AreEqual(0, body.Edges.Count);
        // The boundary now carries conditions on both sides of the module.
        var literal = root.Add(GraphKind.True, 0, 0);
        var invert = root.Add(GraphKind.Not, 0, 0);
        root.Connect(literal.Id, 0, module.Id, first.Id);
        body.Connect(first.Id, 0, secondOut.Id, 0);
        root.Connect(module.Id, secondOut.Id, invert.Id, 0);
        root.Validate();

        body.Remove(first.Id);
        body.Remove(firstOut.Id);
        CollectionAssert.AreEqual(new[] { new GraphEdge(source.Id, 0, module.Id, second.Id), new GraphEdge(module.Id, secondOut.Id, invert.Id, 0) }, root.Edges);
        Assert.AreEqual(0, body.Edges.Count);
        Assert.AreEqual(second.Id, module.Inputs.Single().Id);
        Assert.AreEqual(secondOut.Id, module.Outputs.Single().Id);
        root.Validate();
    }

    /// <summary>IDs are local, may be restored out of order and can use the full positive integer range.</summary>
    [TestMethod]
    public void RestoreExactIdsAndEnforceEndpointScope()
    {
        var root = new BlockGraph();
        Assert.IsFalse(root.IsModule);
        Assert.AreEqual(10, root.Add(10, GraphKind.Module, 0, 0).Id);
        Assert.AreEqual(3, root.Add(3, GraphKind.Input, -1.5f, 3).Id);
        Assert.AreEqual(11, root.Add(GraphKind.Include, 0, 0).Id);
        Assert.IsTrue(root.Contains(3));
        Assert.AreEqual(-1.5f, root.Find(3)!.X);
        Assert.IsNull(root.Find(4));
        var body = root.Find(10)!.Body!;
        Assert.AreEqual(3, body.Add(3, GraphKind.Outlet, 3, 4).Id);
        Assert.AreEqual(3, root.Find(10)!.Outputs.Single().Id);
        foreach (var kind in new[] { GraphKind.Inlet, GraphKind.Outlet })
            Assert.ThrowsExactly<ArgumentException>(() => root.Add(kind, 0, 0));
        foreach (var kind in new[] { GraphKind.Input, GraphKind.Include, GraphKind.Exclude })
            Assert.ThrowsExactly<ArgumentException>(() => body.Add(kind, 0, 0));
        Assert.ThrowsExactly<ArgumentException>(() => root.Add(10, GraphKind.True, 0, 0));
        Assert.ThrowsExactly<ArgumentException>(() => root.Add(0, GraphKind.True, 0, 0));
        Assert.ThrowsExactly<ArgumentException>(() => root.Add((GraphKind)999, 0, 0));
        Assert.ThrowsExactly<ArgumentException>(() => root.Add(GraphKind.True, float.NaN, 0));
        Assert.ThrowsExactly<ArgumentException>(() => root.Find(3)!.Y = float.NegativeInfinity);
        Assert.ThrowsExactly<ArgumentException>(() => body.Find(3)!.Signal = (GraphSignal)999);
        Assert.AreEqual(int.MaxValue, root.Add(int.MaxValue, GraphKind.Exclude, 0, 0).Id);
        Assert.AreEqual(1, root.Add(GraphKind.True, 0, 0).Id);
        root.Validate();
    }

    /// <summary>The complete graph shares its node and module nesting budgets, with capacity released by removal.</summary>
    [TestMethod]
    public void LimitTotalSizeAndModuleDepth()
    {
        var root = new BlockGraph();
        var child = root;
        for (int i = 0; i < BlockGraph.MaxDepth; i++) child = child.Add(GraphKind.Module, 0, 0).Body!;
        Assert.ThrowsExactly<ArgumentException>(() => child.Add(GraphKind.Module, 0, 0));
        for (int i = BlockGraph.MaxDepth; i < BlockGraph.MaxNodes; i++) child.Add(GraphKind.True, 0, 0);
        Assert.ThrowsExactly<ArgumentException>(() => root.Add(GraphKind.False, 0, 0));
        root.Validate();
        child.Remove(child.Nodes[0].Id);
        root.Add(GraphKind.False, 0, 0);
        Assert.ThrowsExactly<ArgumentException>(() => child.Add(GraphKind.False, 0, 0));
        root.Remove(root.Nodes[0].Id);
        root.Add(GraphKind.Module, 0, 0);
        root.Validate();
    }

    /// <summary>Structural validation rejects damaged drafts, including unused wires in nested modules.</summary>
    [TestMethod]
    public void ValidateNestedEdgesAndPruneStalePorts()
    {
        var root = new BlockGraph();
        var module = root.Add(GraphKind.Module, 0, 0);
        var body = module.Body!;
        var inlet = body.Add(GraphKind.Inlet, 0, 0);
        var outlet = body.Add(GraphKind.Outlet, 0, 0);
        var a = body.Add(GraphKind.Not, 0, 0);
        var b = body.Add(GraphKind.Not, 0, 0);
        var input = root.Add(GraphKind.Input, 0, 0);
        root.Connect(input.Id, 0, module.Id, inlet.Id);
        body.Connect(inlet.Id, 0, outlet.Id, 0);
        body.Connect(a.Id, 0, b.Id, 0);
        body.Edges.Add(new GraphEdge(b.Id, 0, a.Id, 0));
        Assert.ThrowsExactly<ArgumentException>(() => root.Validate());
        body.Disconnect(a.Id, 0);
        body.Edges.Add(new GraphEdge(a.Id, 0, b.Id, 0));
        Assert.ThrowsExactly<ArgumentException>(() => root.Validate());
        body.Disconnect(b.Id, 0);
        body.Nodes.Remove(inlet);
        Assert.ThrowsExactly<ArgumentException>(() => root.Validate());
        root.PruneConnections();
        Assert.AreEqual(0, root.Edges.Count);
        Assert.AreEqual(0, body.Edges.Count);
        root.Validate();
        body.Nodes.Add(input);
        Assert.ThrowsExactly<ArgumentException>(() => root.Validate());
    }
}
