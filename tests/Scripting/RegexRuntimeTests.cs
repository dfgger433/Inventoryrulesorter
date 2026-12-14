using System;
using System.Collections.Generic;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json;

namespace SorterTests;

/// <summary>Validates the regex and static text built-ins through the real profile matcher.</summary>
[TestClass]
public sealed class RegexRuntimeTests
{
    private static Func<ItemInfo, bool> Bind(string predicate)
    {
        // Exercise both a custom tag and a named rule reference so all dependency caches are used.
        var tag = new CustomTag("Selected", Array.Empty<string>(), new DynamicTagCondition("return " + predicate + ";"));
        var group = new RuleGroup("Selected", new DynamicTagCondition("return group('Selected');"));
        var outer = new RuleGroup("Outer", new DynamicTagCondition("return ruleGroup('Source','Selected');"));
        var profile = new SortProfile(new[] { new SortRule(new[] { group }, displayName: "Source"), new SortRule(new[] { outer }) }, new[] { tag });
        return item => profile.MatchesGroup(item, outer);
    }

    private static ItemInfo Item(string id = "shared", string name = "", string category = "", string slot = "",
        string modId = "", string modName = "", string tag = "", string quality = "") =>
        new(id, name, modName, false, category, slot, modId: modId, tags: new[] { "other-tag", tag },
            craftingQualities: new[] { new KeyValuePair<string, double>("other-quality", 19), new KeyValuePair<string, double>(quality, 42) });

    private static string Call(string pattern, string? field = null) =>
        "regex(" + JsonConvert.ToString(pattern) + (field == null ? "" : "," + JsonConvert.ToString(field)) + ")";

    /// <summary>IDs are trimmed and compared case-insensitively as whole lines, including punctuation.</summary>
    [TestMethod]
    public void StaticTextIsExactAndEmptyStaticGroupsMatchNothing()
    {
        const string text = " \tOne \r\n\nONE\r two:tag\n .* \n\"quoted\" ";
        var matches = Bind("textIds(" + JsonConvert.ToString(text) + ")");
        foreach (string id in new[] { "oNe", "TWO:TAG", ".*", "\"quoted\"" }) Assert.IsTrue(matches(Item(id)), id);
        foreach (string id in new[] { "", "one_part", " one", "two", "any" }) Assert.IsFalse(matches(Item(id)), id);
        Assert.IsFalse(Bind("textIds('  \\n\\t')")(Item("")));
    }

    /// <summary>Each explicitly selected field and the default union read only real, separate field values.</summary>
    [TestMethod]
    [DataRow("Id", "id:01")]
    [DataRow("Name", "display name")]
    [DataRow("Category", "game-category")]
    [DataRow("EquipmentSlot", "torso")]
    [DataRow("ModId", "author:tools")]
    [DataRow("ModName", "tool workshop")]
    [DataRow("Tag", "steel:tag")]
    [DataRow("Quality", "metal work")]
    public void ScopedAndUnscopedItemFields(string field, string value)
    {
        var item = Item("id:01", "display name", "game-category", "torso", "author:tools", "tool workshop", "steel:tag", "metal work");
        string pattern = "^" + value.ToUpperInvariant() + "$";
        Assert.IsTrue(Bind(Call(pattern, field.ToLowerInvariant()))(item));
        Assert.IsTrue(Bind(Call(pattern))(item));
        Assert.IsFalse(Bind(Call(pattern, field == "Name" ? "Id" : "Name"))(item));
    }

    /// <summary>Exact pattern spelling, whitespace, escapes and delimiters survive script and reference binding.</summary>
    [TestMethod]
    public void PatternsNeverCollideOrLoseWhitespace()
    {
        const string prefix = @"(?-i)^mark:\d";
        const string escaped = " \\"; // Leading space followed by a literal backslash (escaped as a regex below).
        var matches = Bind("(" + Call(@"^\d+$", "Id") + " || " + Call(@"^\D+$", "Id") + ") && " +
            Call(prefix + ":\"x\"\nend $", "Name") + " && " + Call(System.Text.RegularExpressions.Regex.Escape(escaped), "Category"));
        Assert.IsTrue(matches(Item("letters", "mark:2:\"x\"\nend ", escaped)));
        Assert.IsTrue(matches(Item("23", "mark:2:\"x\"\nend ", escaped)));
        Assert.IsFalse(matches(Item("2x", "mark:2:\"x\"\nend ", escaped)));
        Assert.IsFalse(matches(Item("23", "mark:2:\"x\"\nend", escaped)));
        Assert.IsTrue(Bind(Call(" ", "Name"))(Item(name: "two words")));
        Assert.IsFalse(Bind(Call(" ", "Name"))(Item(name: "one")));
    }

    /// <summary>Definition-local caches do not conflate case-sensitive values even for the same logical item ID.</summary>
    [TestMethod]
    [DataRow("Id")]
    [DataRow("Name")]
    [DataRow("Category")]
    [DataRow("EquipmentSlot")]
    [DataRow("ModId")]
    [DataRow("ModName")]
    [DataRow("Tag")]
    [DataRow("Quality")]
    public void PerFieldCacheAndReferencesRespectExactSpelling(string field)
    {
        var lower = Item("same", "same", "same", "same", "same", "same", "same", "same");
        var upper = Item(field == "Id" ? "SAME" : "same", "SAME", "SAME", "SAME", "SAME", "SAME", "SAME", "SAME");
        var matches = Bind(Call("(?-i)^SAME$", field));
        Assert.IsFalse(matches(lower));
        Assert.IsTrue(matches(upper));
        Assert.IsFalse(matches(lower));
        Assert.IsTrue(matches(upper));
    }

    /// <summary>The unscoped regex checks current snapshots, not arbitrary item properties or joined values.</summary>
    [TestMethod]
    public void AllFieldsHonorSnapshotChangesAndFieldBoundaries()
    {
        var matches = Bind(Call("^target$"));
        Assert.IsFalse(matches(Item()));
        Assert.IsTrue(matches(Item(name: "target")));
        Assert.IsFalse(matches(Item().WithRuntimeState(ammoType: "target")));
        Assert.IsFalse(Bind(Call("42"))(Item(quality: "not-the-amount")));
        Assert.IsFalse(Bind(Call("two.*three"))(Item(name: "two", category: "three")));
        Assert.IsFalse(Bind(Call("^$"))(Item()));
    }

    /// <summary>Text input filters individual raw lines before conversion to the static group.</summary>
    [TestMethod]
    public void TextStreamFiltersBeforeTrimmingOrDeduplicating()
    {
        const string text = "One\r\n TwO \rTWO\r\nNO\n  \n Three \n";
        string selected = RegexItemFilter.FilterLines("^ t.* $", text);
        Assert.AreEqual(" TwO \n Three ", selected);
        var matches = Bind("textIds(" + JsonConvert.ToString(selected) + ")");
        Assert.IsTrue(matches(Item("two")));
        Assert.IsTrue(matches(Item("three")));
        Assert.IsFalse(matches(Item("other", "two")));
    }

    /// <summary>Invalid names, arity, dynamic arguments, invalid syntax and JS regex literals fail before item evaluation.</summary>
    [TestMethod]
    [DataRow("regex('[abc')")]
    [DataRow("regex('')")]
    [DataRow("regex()")]
    [DataRow("regex('x','Id','Name')")]
    [DataRow("regex('x','')")]
    [DataRow("regex('x','1')")]
    [DataRow("regex('x','Name:Id')")]
    [DataRow("regex('x','AmmoType')")]
    [DataRow("regex('x','CustomTag')")]
    [DataRow("regex(/x/i)")]
    [DataRow("regex('x', true)")]
    [DataRow("textIds()")]
    [DataRow("textIds('x','y')")]
    [DataRow("textIds(tag('a'))")]
    public void BadArgumentsFailEvenInDeadBranches(string predicate)
    {
        var error = Assert.ThrowsExactly<ArgumentException>(() => new DynamicTagCondition("return true ||\n" + predicate + ";"));
        StringAssert.Contains(error.Message, "line 2, column");
    }

    /// <summary>Bounds apply to field values without truncating anchored matches or blocking compilation indefinitely.</summary>
    [TestMethod]
    public void PatternAndInputLimitsHaveExactBoundaries()
    {
        RegexItemFilter.Validate(new string('x', RegexItemFilter.MaxPatternLength));
        var error = Assert.ThrowsExactly<ArgumentException>(() => new DynamicTagCondition("return " + Call(new string('x', RegexItemFilter.MaxPatternLength + 1)) + ";"));
        StringAssert.Contains(error.Message, RegexItemFilter.MaxPatternLength.ToString());
        string longest = new string('x', RegexItemFilter.MaxInputLength);
        var matches = Bind(Call("^x+$", "Id"));
        Assert.IsTrue(matches(Item(longest)));
        Assert.IsFalse(matches(Item(longest + "!")));
        Assert.IsFalse(matches(Item(longest + "x")));
    }

    /// <summary>A pathological expression cannot abort sorting or silently discard an expensive text preview.</summary>
    [TestMethod]
    [Timeout(5000)]
    public void BacktrackingTimeoutRejectsItemAndDiagnosesTextPreview()
    {
        string pattern = @"^(a+)+$";
        string expensive = new string('a', 1000) + "!";
        var matches = Bind(Call(pattern, "Id"));
        Assert.IsFalse(matches(Item(expensive)));
        Assert.IsTrue(matches(Item("aaaa")));
        var error = Assert.ThrowsExactly<ArgumentException>(() => RegexItemFilter.FilterLines(pattern, expensive));
        StringAssert.Contains(error.Message, "timed out");
    }
}
