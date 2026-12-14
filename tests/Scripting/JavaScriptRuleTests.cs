using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace InventoryRuleSorter.Tests;

[TestClass]
public sealed class JavaScriptRuleTests
{
    private static readonly ItemInfo Item = new("aa", "Sample", "", true, "", "", weight: 2.5, tags: new[] { "Metal" });

    [TestMethod]
    public void RunsStandardJsWithFreshRealmsAndThreadSafePreparedProgram()
    {
        var rule = JavaScriptRule.Compile(@"
const label = /^(?:metal|wood)$/i;
function norm(s) { return s.trim().toLowerCase(); }
function matches(item) {
    globalThis.visits = (globalThis.visits ?? 0) + 1;
    return globalThis.visits === 1 && item.tags.map(norm).some(x => label.test(x))
        && Math.round(item.weight * 2) === 5 && typeof System === 'undefined' && typeof group === 'undefined';
}");
        Parallel.For(0, 10, _ => Assert.IsTrue(rule.Evaluate(Item, _ => false)));
    }

    [TestMethod]
    public void BindsFixedReferencesInSourceOrderAndForwardsHostExceptions()
    {
        var js = JavaScriptRule.Compile(@"function matches(item, context) {
            const a = () => context.group(' Blue ');
            return a() || context.rule('Green') || context.ruleGroup('R','G') || context.group('blue');
        }");
        CollectionAssert.AreEqual(new[] { "custom:Blue", "rule:Green", "rulegroup:R/G" }, js.References.ToArray());
        Assert.IsTrue(js.Evaluate(Item, s => s == "rulegroup:R/G"));
        Assert.IsTrue(js.Evaluate(Item, _ => js.Evaluate(Item, s => s == "custom:Blue")));
        var sentinel = new InvalidOperationException("defer");
        Assert.AreSame(sentinel, Assert.ThrowsExactly<InvalidOperationException>(() => js.Evaluate(Item, _ => throw sentinel)));
    }

    [TestMethod]
    public void RenamedParametersAndDeepProfileReferencesWork()
    {
        var leaf = DynamicTagCondition.FromJavaScript(@"function matches({ tags }, ctx) {
            const other = { ctx: tags.length, context: 2 }; return other.ctx === 1 && other.context === 2 && ctx.group('Base');
        }");
        var group = new RuleGroup("G", leaf);
        var tags = Enumerable.Range(0, 36).Select(i => new CustomTag("Tag" + i, Array.Empty<string>(),
            DynamicTagCondition.FromJavaScript("function matches(stack, c) {return stack.id === 'aa' && " +
                (i == 0 ? "c.rule('R') && c.ruleGroup('R','G')" : "c.group('Tag" + (i - 1) + "')") + ";}")));
        var profile = new SortProfile(new[] { new SortRule(new[] {group}, displayName: "R") }, tags.Append(new CustomTag("Base", new[] { "aa" })));
        Assert.IsTrue(profile.HasCustomTag(Item, "Tag35"));
    }

    [TestMethod]
    [DataRow("const c = context; return c.group('x');")]
    [DataRow("return context['group']('x');")]
    [DataRow("return context.group('x' + 'y');")]
    [DataRow("return context.ruleGroup('x');")]
    [DataRow("return arguments[1].rule(item.id);")]
    public void RejectsOpaqueDependencies(string body)
    {
        Assert.ThrowsExactly<ArgumentException>(() => JavaScriptRule.Compile("function matches(item, context) {" + body + "}"));
    }

    [TestMethod]
    public void RejectsBadSourcesAndNonBooleanResultsAndStopsRunawayCode()
    {
        Assert.ThrowsExactly<ArgumentException>(() => JavaScriptRule.Compile("return true"));
        Assert.ThrowsExactly<ArgumentException>(() => JavaScriptRule.Compile("async function matches(item) { return true; }"));
        foreach (var source in new[] { "return 1;", "while(true) {}", "return Function('return true')();", "throw Error('oops');" })
        {
            var js = JavaScriptRule.Compile("function matches(item) {" + source + "}");
            Assert.ThrowsExactly<ArgumentException>(() => js.Evaluate(Item, _ => false));
        }
    }
}
