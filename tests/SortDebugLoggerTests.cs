using System;
using System.IO;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

[TestClass]
public sealed class SortDebugLoggerTests
{
    [TestMethod]
    public void WritesDebugLogsOnlyWhenEnabled()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "irs-debug-" + Guid.NewGuid().ToString("N"));
        string debugDir = Path.Combine(root, "debug");
        Directory.CreateDirectory(root);
        try
        {
            var index = new MaterialRecipeIndex(["ore"], [new("plate", 1, [["ore"]])]);
            var profile = new SortProfile([new SortRule(RuleKind.Id)]);
            var items = new[] { new ItemInfo("plate", "Plate", null, true, "material", null) };

            SortDebugLogger.Configure(root, isEnabled: false);
            Assert.IsFalse(SortDebugLogger.Enabled);
            SortDebugLogger.LogMaterialIndex(index, 2, 1);
            RuleSorter.Sort(items, profile);
            Assert.IsFalse(Directory.Exists(debugDir));

            SortDebugLogger.SetEnabled(true);
            Assert.IsTrue(SortDebugLogger.Enabled);
            Assert.IsTrue(File.Exists(Path.Combine(debugDir, "material-index.log")));
            string indexLog = File.ReadAllText(Path.Combine(debugDir, "material-index.log"));
            StringAssert.Contains(indexLog, "ore(T0)");
            StringAssert.Contains(indexLog, "plate(T1)");

            RuleSorter.Sort(items, profile);
            string sortLogPath = Path.Combine(debugDir, "last-sort.log");
            Assert.IsTrue(File.Exists(sortLogPath));
            StringAssert.Contains(File.ReadAllText(sortLogPath), "id=plate");
        }
        finally
        {
            SortDebugLogger.Reset();
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
