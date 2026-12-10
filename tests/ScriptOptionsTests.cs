using System;
using System.Collections.Generic;
using System.Linq;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

/// <summary>Contracts for the option editor's generated JS and its lossless form import.</summary>
[TestClass]
public sealed class ScriptOptionsTests
{
    /// <summary>Checks the ALL/ANY/NONE truth table against the actual script evaluator.</summary>
    [TestMethod]
    public void ThreeGroupsProduceTheExpectedTruthTable()
    {
        var form = new ScriptOptions();
        var predicates = Enumerable.Range(0, 6).Select(i => new ScriptPredicate("tag", i.ToString())).ToArray();
        form.All.AddRange(predicates.Take(2));
        form.Any.AddRange(predicates.Skip(2).Take(2));
        form.None.AddRange(predicates.Skip(4));
        var condition = new DynamicTagCondition(form.BuildScript());
        for (int mask = 0; mask < 64; mask++)
        {
            bool expected = (mask & 3) == 3 && (mask & 12) != 0 && (mask & 48) == 0;
            Assert.AreEqual(expected, condition.Evaluate(token => (mask & (1 << int.Parse(token.Substring(4)))) != 0), $"mask={mask}");
        }
    }

    /// <summary>All eight combinations of absent/singleton groups survive generation and reopening.</summary>
    [TestMethod]
    public void EmptyAndSingletonGroupsRemainDistinct()
    {
        for (int groups = 0; groups < 8; groups++)
        {
            var form = new ScriptOptions();
            if ((groups & 1) != 0) form.All.Add(new ScriptPredicate("role", "tool"));
            if ((groups & 2) != 0) form.Any.Add(new ScriptPredicate("hasQuality"));
            if ((groups & 4) != 0) form.None.Add(new ScriptPredicate("tag", "blocked"));
            string script = form.BuildScript();
            Assert.IsTrue(ScriptOptions.TryImport(script, out var opened));
            Assert.AreEqual(form.All.Count, opened.All.Count);
            Assert.AreEqual(form.Any.Count, opened.Any.Count);
            Assert.AreEqual(form.None.Count, opened.None.Count);
            Assert.AreEqual(script, opened.BuildScript());
            var condition = new DynamicTagCondition(script);
            Assert.AreEqual((groups & 4) == 0, condition.Evaluate(_ => true));
            Assert.AreEqual((groups & 3) == 0, condition.Evaluate(_ => false));
        }
    }

    /// <summary>Values are JS string literals, not code or delimiters; ordering and edits persist.</summary>
    [TestMethod]
    public void ReopenAndEditDecodedValues()
    {
        const string value = "电池\"\\\n\r\t\u2028\u2029, ' && tag('spare')";
        var form = new ScriptOptions();
        form.All.Add(new ScriptPredicate("matches", "Id", value));
        form.Any.Add(new ScriptPredicate("tag", "first"));
        form.Any.Add(new ScriptPredicate("tag", value));
        form.None.Add(new ScriptPredicate("ruleGroup", "Rule \"A\"", "Group (B)"));
        string script = form.BuildScript();
        Assert.IsTrue(ScriptOptions.TryImport(script, out var opened));
        Assert.AreEqual(script, opened.BuildScript());
        Assert.AreEqual(value, opened.All.Single().Second);
        Assert.AreEqual(value, opened.Any[1].First);
        Assert.AreEqual("Group (B)", opened.None.Single().Second);
        opened.All[0] = new ScriptPredicate("matches", "Id", "edited");
        opened.Any.RemoveAt(0);
        opened.None.Add(new ScriptPredicate("tag", "new exclusion"));
        var edited = new DynamicTagCondition(opened.BuildScript());
        var hits = new HashSet<string> { "field:Id:edited", "tag:" + value };
        Assert.IsTrue(edited.Evaluate(hits.Contains));
        hits.Add("tag:new exclusion");
        Assert.IsFalse(edited.Evaluate(hits.Contains));
        Assert.IsTrue(ScriptOptions.TryImport(edited.Script, out var again));
        Assert.AreEqual(edited.Script, again.BuildScript());
    }

    /// <summary>Never silently imports part of an incompatible script.</summary>
    /// <param name="script">Blank, malformed, or not representable by the option groups.</param>
    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("return false;")]
    [DataRow("return tag('single');")]
    [DataRow("const t = true; return t;")]
    [DataRow("return (true) && (true) && !(false); return false;")]
    [DataRow("return (tag('good')) && (true) && !(unknown());")]
    [DataRow("return (tag('unterminated) && true && !false;")]
    public void UnsupportedSourcesGetAFreshDraft(string script)
    {
        Assert.IsFalse(ScriptOptions.TryImport(script, out var form));
        Assert.AreEqual(0, form.Count);
    }

    /// <summary>The maximum visible count fits the JS evaluator and supports reopening.</summary>
    [TestMethod]
    public void FullGroupFitsEngineBudgets()
    {
        var form = new ScriptOptions();
        for (int i = 0; i < ScriptOptions.MaxConditions; i++) form.None.Add(new ScriptPredicate("matches", "Id", i.ToString()));
        var condition = new DynamicTagCondition(form.BuildScript());
        Assert.AreEqual(ScriptOptions.MaxConditions, condition.References.Count);
        Assert.IsTrue(ScriptOptions.TryImport(condition.Script, out var opened));
        Assert.AreEqual(form.Count, opened.Count);
        Assert.IsFalse(ScriptOptions.TryImport(new string('(', 513) + "true" + new string(')', 513), out _));
    }
}
