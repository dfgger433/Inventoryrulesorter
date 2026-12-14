using System;
using System.Linq;
using Acornima;
using Acornima.Ast;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

/// <summary>Verifies that visual conditions round-trip through JavaScript and runtime lookups.</summary>
[TestClass]
public sealed class ScriptPredicateTests
{
    /// <summary>Each built-in keeps its literal parameters and binds the expected runtime token.</summary>
    [TestMethod]
    [DataRow("hasQuality", "", "", "has:quality")]
    [DataRow("tag", "metal", "", "tag:metal")]
    [DataRow("group", "手工工具", "", "custom:手工工具")]
    [DataRow("rule", "供应品 / 物资", "", "rule:供应品 / 物资")]
    [DataRow("ruleGroup", "库存", "Metal:1", "rulegroup:库存/Metal:1")]
    [DataRow("role", "Material", "", "role:material")]
    [DataRow("quality", "cutting", "", "quality:cutting")]
    [DataRow("matches", "category", "Tools", "field:Category:Tools")]
    public void EveryBuiltinRoundTrips(string fn, string first, string second, string token)
    {
        var condition = new ScriptPredicate(fn, first, second);
        string call = condition.ToScript();
        Assert.IsTrue(ScriptPredicate.TryReadCall(Read(call), out var loaded));
        Assert.AreEqual(fn, loaded.Function);
        Assert.AreEqual(first, loaded.First);
        Assert.AreEqual(second, loaded.Second);
        CollectionAssert.AreEqual(new[] { token }, new DynamicTagCondition("return " + call + ";").References.ToArray());
    }

    /// <summary>Quotes, backslashes, controls and Unicode line separators stay inside the original argument.</summary>
    [TestMethod]
    public void UserTextCannotBecomeJavaScript()
    {
        const string name = "刀具\"), role('tool') || (\"\\\n\r\t\0\u001f\u2028\u2029🔧末尾";
        var predicate = new ScriptPredicate("matches", "Name", name);
        var runtime = new DynamicTagCondition("return " + predicate.ToScript() + ";");
        CollectionAssert.AreEqual(new[] { "field:Name:" + name }, runtime.References.ToArray());
        Assert.IsTrue(ScriptPredicate.TryReadCall(Read(predicate.ToScript()), out var result));
        Assert.AreEqual(name, result.Second);
    }

    /// <summary>All match fields that the runtime allows can be generated and read.</summary>
    [TestMethod]
    public void AllRuntimeFieldsCanBeRepresented()
    {
        foreach (var field in Enum.GetValues<RuleMatchField>())
        {
            if (field == RuleMatchField.CustomTag) continue;
            string val = field is RuleMatchField.HasAmmo or RuleMatchField.HasBattery or RuleMatchField.HasLiquid ? "true" : "1";
            var p = new ScriptPredicate("matches", field.ToString(), val);
            var runtime = new DynamicTagCondition("return " + p.ToScript() + ";");
            Assert.AreEqual($"field:{field}:{val}", runtime.References[0]);
            Assert.IsTrue(ScriptPredicate.TryReadCall(Read(p.ToScript()), out _));
        }
    }

    /// <summary>Malformed calls and invalid field values cannot be silently imported.</summary>
    [TestMethod]
    [DataRow("tag('')")]
    [DataRow("hasQuality('ignored')")]
    [DataRow("quality()")]
    [DataRow("role('other')")]
    [DataRow("matches('CustomTag','name')")]
    [DataRow("matches('1','name')")]
    [DataRow("matches('BatteryCharge','NaN')")]
    [DataRow("matches('LiquidCapacity','Infinity')")]
    [DataRow("matches('HasLiquid','sometimes')")]
    [DataRow("ruleGroup('Workshop','a/b')")]
    [DataRow("ruleGroup('Workshop',' ')")]
    [DataRow("api.tag('value')")]
    [DataRow("tag(variable)")]
    [DataRow("quality(2)")]
    [DataRow("tag?.('value')")]
    [DataRow("unknown('value')")]
    public void UnsupportedCallsAreRejected(string code) => Assert.IsFalse(ScriptPredicate.TryReadCall(Read(code), out _));

    private static Expression Read(string code) => ((ExpressionStatement)new Parser().ParseScript(code).Body[0]).Expression;
}
