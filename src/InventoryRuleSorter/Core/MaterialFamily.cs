namespace InventoryRuleSorter;

/// <summary>The assigned material family and its position within the family.</summary>
internal readonly struct MaterialFamily
{
    internal readonly string Root;
    internal readonly double Weight;
    internal readonly bool IsRoot;
    // Explicit families use negative steps for ingredients and positive steps for products.
    internal readonly int RecipeSteps;

    internal MaterialFamily(string root, double weight, bool isRoot, int recipeSteps = 0) =>
        (Root, Weight, IsRoot, RecipeSteps) = (root, weight, isRoot, recipeSteps);

    internal static int Compare(MaterialFamily? left, MaterialFamily? right, SortRule rule)
    {
        if (left is not MaterialFamily a || right is not MaterialFamily b)
            return right.HasValue.CompareTo(left.HasValue);
        int order = rule.Rank(a.Root).CompareTo(rule.Rank(b.Root));
        if (order != 0) return order;
        order = string.CompareOrdinal(a.Root, b.Root);
        if (order != 0) return order;
        order = a.RecipeSteps.CompareTo(b.RecipeSteps);
        if (order != 0) return order;
        order = b.IsRoot.CompareTo(a.IsRoot);
        if (order != 0) return order;
        return rule.Descending ? b.Weight.CompareTo(a.Weight) : a.Weight.CompareTo(b.Weight);
    }
}
