extern alias GameAssembly;

global using CraftingQuality = GameAssembly::CraftingQuality;
global using Recipe = GameAssembly::Recipe;
global using Recipes = GameAssembly::Recipes;
using RecipeItem = GameAssembly::RecipeItem;
using InventoryRuleSorter;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SorterTests;

[TestClass]
public sealed class RecipeRoleIndexTests
{
    [TestMethod]
    public void SolidSlotsMatchExactIdsAndQualityThresholdsAndCombineRoles()
    {
        var index = Index(
            new RecipeItem { specific = true, specificId = "stock", destroyItem = true },
            new RecipeItem { quality = new CraftingQuality("cutting", 2), destroyItem = false });

        Assert.AreEqual(CraftingRole.None, index.GetRoles("Stock", null));
        Assert.AreEqual(CraftingRole.Material, index.GetRoles("stock", [new("cutting", 1.99f)]));
        Assert.AreEqual(CraftingRole.Tool | CraftingRole.Material, index.GetRoles("stock", [new("cutting", 2)]));
        Assert.AreEqual(CraftingRole.Tool, index.GetRoles("blade", [new("cutting", 3)]));
        Assert.AreEqual(CraftingRole.None, index.GetRoles("blade", [new("Cutting", 3)]));
    }

    [TestMethod]
    public void IgnoredIdExcludesOnlyThatSlotForBothKindsOfInput()
    {
        var index = Index(
            new RecipeItem { specific = true, specificId = "blocked", ignoredId = "blocked" },
            new RecipeItem { quality = new CraftingQuality("wood"), ignoredId = "blocked" },
            new RecipeItem { specific = true, specificId = "blocked", destroyItem = false });

        Assert.AreEqual(CraftingRole.Tool, index.GetRoles("blocked", [new("wood")]));
        Assert.AreEqual(CraftingRole.Material, index.GetRoles("other", [new("wood")]));
    }

    [TestMethod]
    public void LiquidSlotsAndOtherItemsNeverContributeRolesToAContainer()
    {
        var index = Index(
            new RecipeItem { isLiquid = true, specific = true, specificId = "bottle" },
            new RecipeItem { isLiquid = true, quality = new CraftingQuality("water"), destroyItem = false },
            new RecipeItem { specific = true, specificId = "child" });

        Assert.AreEqual(CraftingRole.Material, index.GetRoles("child", null));
        Assert.AreEqual(CraftingRole.None, index.GetRoles("bottle", [new("water")]));
    }

    [TestMethod]
    public void JavaScriptRecognizesRecipeResultIdsAndSolidRoles()
    {
        var index = new RecipeRoleIndex([
            new Recipe { result = new GameAssembly::RecipeResult { id = "plank" }, items = [
                new RecipeItem { specific = true, specificId = "wood" },
                new RecipeItem { quality = new CraftingQuality("cutting", 2), destroyItem = false },
                new RecipeItem { specific = true, specificId = "water", isLiquid = true },
            ] },
            new Recipe { result = new GameAssembly::RecipeResult { id = "juice", isLiquid = true }, items = [
                new RecipeItem { specific = true, specificId = "wood" },
            ] },
        ]);
        bool Matches(string id, string condition, params CraftingQuality[] qualities)
        {
            var item = index.Apply(new ItemInfo(id, id, null, true, null, null), [.. qualities]);
            return JavaScriptRule.Compile("function matches(item) { return " + condition + "; }")
                .Evaluate(item.WithRuntimeState(), _ => false);
        }
        Assert.IsTrue(Matches("wood", "item.hasRecipe() && item.hasRecipe(' Plank ', 'material') && item.hasRecipe('juice') && !item.hasRecipe('plank', 'tool')"));
        Assert.IsTrue(Matches("saw", "item.hasRecipe('plank', 'tool') && !item.hasRecipe('plank', 'material')", new CraftingQuality("cutting", 2)));
        Assert.IsTrue(Matches("plank", "item.hasRecipe('plank', 'product') && !item.hasRecipe('plank', 'invalid')"));
        Assert.IsFalse(Matches("saw", "item.hasRecipe()", new CraftingQuality("cutting", 1)));
        Assert.IsFalse(Matches("juice", "item.hasRecipe()"));
        Assert.IsFalse(Matches("water", "item.hasRecipe('plank')"));
    }

    private static RecipeRoleIndex Index(params RecipeItem[] slots) =>
        new([new Recipe { items = [.. slots] }]);
}
