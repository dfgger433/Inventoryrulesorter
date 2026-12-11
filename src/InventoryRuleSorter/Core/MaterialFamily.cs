namespace InventoryRuleSorter;

/// <summary>The assigned base material and its quantity per unit of the item.</summary>
internal readonly struct MaterialFamily
{
    internal readonly string Root;
    internal readonly double Weight;
    internal readonly bool IsRoot;

    internal MaterialFamily(string root, double weight, bool isRoot) =>
        (Root, Weight, IsRoot) = (root, weight, isRoot);

    internal static int Compare(MaterialFamily? left, MaterialFamily? right, SortRule rule)
    {
        if (left is not MaterialFamily a || right is not MaterialFamily b)
            return right.HasValue.CompareTo(left.HasValue);
        int order = rule.Rank(a.Root).CompareTo(rule.Rank(b.Root));
        if (order != 0) return order;
        order = string.CompareOrdinal(a.Root, b.Root);
        if (order != 0) return order;
        order = b.IsRoot.CompareTo(a.IsRoot);
        if (order != 0) return order;
        return rule.Descending ? b.Weight.CompareTo(a.Weight) : a.Weight.CompareTo(b.Weight);
    }
}
