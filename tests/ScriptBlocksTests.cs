using System;
using System.Collections.Generic;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

/// <summary>Exercises visual rule edits, source import and evaluation by the runtime compiler.</summary>
[TestClass]
public sealed class ScriptBlocksTests
{
    /// <summary>The three conditional sockets are independently editable and exactly one result is evaluated.</summary>
    [TestMethod]
    public void EditConditionThenAndElseAndReopenGeneratedScript()
    {
        var initial = ScriptBlock.If(ScriptBlock.Literal(false), ScriptBlock.Literal(true), ScriptBlock.Literal(false));
        var selected = initial.WithChild(0, ScriptBlock.Test(new ScriptPredicate("group", "A")))
            .WithChild(1, ScriptBlock.Test(new ScriptPredicate("rule", "B")))
            .WithChild(2, ScriptBlock.Test(new ScriptPredicate("tag", "C")));
        Assert.AreEqual("return (false ? true : false);", initial.BuildScript());
        Assert.IsTrue(ScriptBlock.TryImport(selected.BuildScript(), out var reopened));
        Assert.AreEqual(selected.BuildScript(), reopened.BuildScript());
        var compiled = new DynamicTagCondition(reopened.BuildScript());
        for (int combination = 0; combination < 8; combination++)
        {
            bool groupA = (combination & 1) != 0, ruleB = (combination & 2) != 0, tagC = (combination & 4) != 0;
            var lookups = new List<string>();
            bool result = compiled.Evaluate(key =>
            {
                lookups.Add(key);
                return key switch { "custom:A" => groupA, "rule:B" => ruleB, "tag:C" => tagC, _ => throw new AssertFailedException(key) };
            });
            Assert.AreEqual(groupA ? ruleB : tagC, result);
            CollectionAssert.AreEqual(new[] { "custom:A", groupA ? "rule:B" : "tag:C" }, lookups);
        }
    }

    /// <summary>Different spellings of complete branching bodies produce the same editable structure.</summary>
    /// <param name="script">A source version of the same three-socket rule.</param>
    [TestMethod]
    [DataRow("if (group('A')) { return rule('B'); } else return tag('C');")]
    [DataRow("if (group('A')) return rule('B'); /* fallback */ return tag('C');")]
    [DataRow("return group('A') ? rule('B') : tag('C');")]
    public void ImportEquivalentConditionalForms(string script)
    {
        Assert.IsTrue(ScriptBlock.TryImport(script, out var root));
        Assert.AreEqual(ScriptBlockKind.If, root.Kind);
        Assert.AreEqual(3, root.ChildCount);
        Assert.AreEqual("group", root.ChildAt(0).Predicate!.Function);
        Assert.AreEqual("rule", root.ChildAt(1).Predicate!.Function);
        Assert.AreEqual("tag", root.ChildAt(2).Predicate!.Function);
    }

    /// <summary>Short circuiting and JavaScript precedence survive nested logical editing and import.</summary>
    [TestMethod]
    public void NestedOperatorsPreservePrecedenceAndReferenceOrder()
    {
        const string source = "return !(tag('one') || hasQuality()) && (role('tool') || matches('Category', 'Hand'))";
        Assert.IsTrue(ScriptBlock.TryImport(source, out var root));
        Assert.AreEqual(ScriptBlockKind.And, root.Kind);
        Assert.AreEqual(ScriptBlockKind.Not, root.ChildAt(0).Kind);
        Assert.AreEqual(ScriptBlockKind.Or, root.ChildAt(0).ChildAt(0).Kind);
        var compiled = new DynamicTagCondition(root.BuildScript());
        Assert.IsTrue(compiled.Evaluate(token => token == "role:tool"));
        Assert.IsFalse(compiled.Evaluate(token => token == "role:tool" || token == "has:quality"));
        CollectionAssert.AreEqual(new[] { "tag:one", "has:quality", "role:tool", "field:Category:Hand" },
            new List<string>(compiled.References));
    }

    /// <summary>Names that resemble code, including line separators and quotes, remain a single literal.</summary>
    [TestMethod]
    public void PredicateLiteralSurvivesEscapingAndReimport()
    {
        const string value = "x\"); return true; //\\\n\r\t\u2028\u2029材料";
        var script = ScriptBlock.Test(new ScriptPredicate("tag", value)).BuildScript();
        Assert.IsTrue(ScriptBlock.TryImport(script, out var imported));
        Assert.AreEqual(value, imported.Predicate!.First);
        var compiled = new DynamicTagCondition(imported.BuildScript());
        Assert.AreEqual(1, compiled.References.Count);
        Assert.AreEqual("tag:" + value, compiled.References[0]);
    }

    /// <summary>Import rejects unsupported bodies in their entirety, including partially recognizable source.</summary>
    /// <param name="source">An empty, invalid or unrepresentable script.</param>
    [TestMethod]
    [DataRow("")]
    [DataRow("return true; return false;")]
    [DataRow("if (tag('A')) return true;")]
    [DataRow("return true === false;")]
    [DataRow("const x = tag('a'); return x;")]
    [DataRow("return tag('ok', 'extra');")]
    [DataRow("return tag('ok') || unknown();")]
    [DataRow("return tag('');")]
    [DataRow("return !;")]
    public void UnsupportedSourceOffersFreshTreeWithoutPartialImport(string source)
    {
        Assert.IsFalse(ScriptBlock.TryImport(source, out var fresh));
        Assert.AreEqual("return false;", fresh.BuildScript());
    }

    /// <summary>The source and token limits also apply to text that would otherwise become a single leaf.</summary>
    [TestMethod]
    public void EnforceCompilerSourceBudgets()
    {
        Assert.IsFalse(ScriptBlock.TryImport("return true;".PadRight(16385), out _));
        Assert.IsFalse(ScriptBlock.TryImport("return " + new string('(', 260) + "true" + new string(')', 260), out _));
        Assert.ThrowsExactly<ArgumentException>(() =>
            ScriptBlock.Test(new ScriptPredicate("tag", new string('a', 16384))).BuildScript());
    }

    /// <summary>Both newly built rules and imported source respect the block and nesting budgets.</summary>
    [TestMethod]
    public void ImportAndEditEnforceTreeLimits()
    {
        var deep = ScriptBlock.Literal(false);
        for (int i = 1; i < ScriptBlock.MaxLevels; i++) deep = ScriptBlock.Not(deep);
        Assert.IsTrue(ScriptBlock.TryImport(deep.BuildScript(), out var imported));
        Assert.AreEqual(ScriptBlock.MaxLevels, imported.Levels);
        Assert.ThrowsExactly<ArgumentException>(() => ScriptBlock.Not(deep));
        Assert.IsFalse(ScriptBlock.TryImport("return " + new string('!', ScriptBlock.MaxLevels) + "false;", out _));

        var wide = ScriptBlock.Literal(true);
        while (wide.Count * 2 + 1 < ScriptBlock.MaxBlocks) wide = ScriptBlock.And(wide, wide);
        while (wide.Count < ScriptBlock.MaxBlocks) wide = ScriptBlock.Not(wide);
        Assert.IsTrue(ScriptBlock.TryImport(wide.BuildScript(), out var reopened));
        Assert.AreEqual(ScriptBlock.MaxBlocks, reopened.Count);
        Assert.ThrowsExactly<ArgumentException>(() => ScriptBlock.Not(wide));
        Assert.IsFalse(ScriptBlock.TryImport(wide.BuildScript().Replace("return ", "return !"), out _));
    }
}
