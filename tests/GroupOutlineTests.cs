using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace InventoryRuleSorter.Tests;

[TestClass]
public sealed class GroupOutlineTests
{
    private const GroupEdges All = GroupEdges.Left | GroupEdges.Right | GroupEdges.Top | GroupEdges.Bottom;

    [TestMethod]
    public void JoinedRegionFollowsFourNeighborsAndClosesItsRaggedLastRow()
    {
        string[] page = { "a", "a", "b", "a", "b" };
        Assert.AreEqual(GroupEdges.Left | GroupEdges.Top, GroupOutlineRenderer.Edges(page, 0, 3));
        Assert.AreEqual(GroupEdges.Top | GroupEdges.Right | GroupEdges.Bottom, GroupOutlineRenderer.Edges(page, 1, 3));
        Assert.AreEqual(All, GroupOutlineRenderer.Edges(page, 2, 3));
        Assert.AreEqual(GroupEdges.Left | GroupEdges.Bottom | GroupEdges.Right, GroupOutlineRenderer.Edges(page, 3, 3));
        Assert.AreEqual(All, GroupOutlineRenderer.Edges(page, 4, 3));
    }

    [TestMethod]
    public void RowWrapAndPageBoundariesDoNotMergeEnds()
    {
        string[] firstPage = { "a", "b", "b", "a" };
        for (int i = 0; i < firstPage.Length; i++) Assert.AreEqual(All, GroupOutlineRenderer.Edges(firstPage, i, 2));
        Assert.AreEqual(All, GroupOutlineRenderer.Edges(new[] { "a" }, 0, 2));
        Assert.AreEqual(GroupEdges.None, GroupOutlineRenderer.Edges(new[] { "x", "x", "x", "x", "x", "x", "x", "x", "x" }, 4, 3));
    }

    [TestMethod]
    public void SharedColorDependsOnKeyContentAcrossViews()
    {
        var cutting = GroupOutlineRenderer.ColorFor("tool:single:cutting");
        Assert.AreEqual(cutting, GroupOutlineRenderer.ColorFor(new string("tool:single:cutting".ToCharArray())));
        Assert.AreNotEqual(cutting, GroupOutlineRenderer.ColorFor("tool:single:hammering"));
    }
}
