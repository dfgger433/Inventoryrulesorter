# Material recipe tiers

[Guide](README.md) · [简体中文](../zh_cn/MATERIAL-RECIPE.md)

The bundled **Default sorting** rule (formerly “Visual similarity”) identifies solid materials from base-game and mod recipes. Items with the `material` category or tag, or produced by a recipe in the `Materials` category, retain their material status. Starting at **tier 2**, being consumed by a recipe is no longer enough on its own. For example, canteens, bread and flashlights leave the materials section, while sticks and planks stay in the wood family. Products removed from the section still count toward recipe dependencies and the tiers of later products.

Being a material does not guarantee a place in the materials section. Equipment, tools and containers take their own groups first. By default, modded items use fallback mode, where consumed ingredients and their products share a recipe group. See [visual groups and how to enable them](VISUAL-SIMILARITY.md).

## Material families and ordering

Processing chains based on a single material form a family. A composite recipe that uses materials from different families does not merge those families. Materials without a family follow grouped materials. These items have special grouping rules:

- **Bundle of wires**: grouping ignores the plastic chunk, giving the order corroded copper ore → processed copper → bundle of wires. The plastic chunk still counts in the actual recipe and crafting tier.
- **Circuit board and LCD screen** (`circuitboard`, `lcdscreen`): both belong to the copper family `rawcopper`. This does not change the recipe inputs or outputs.
- **Closed stonefruit** (`stonefruitclosed`): belongs to the `stonefruitopen` family and precedes the opened fruit. Even if opening the fruit is an item action, this adds only a local ordering constraint, not a recipe.
- **Batteries**: base-game batteries have a separate purpose group before materials, with no material family or material tier. The sorter starts at the small battery and follows consumption links forward only to other batteries: small → medium → large. Ingredients, auxiliary materials and battery-powered devices do not join the group.
- **Torn bandage and casing**: neither joins a recipe family, but both retain their crafting tier and recipe information. The default visual rule places them in the [base-game purpose groups](VANILLA-GROUPS.md) for bandages and dressings, and ammunition and casings, respectively. Even if a mod adds a recipe for making string from a torn bandage, the bandage will not appear between the two kinds of cordage.

Within a group, ingredients present in the current list come before their products. The sorter tries to keep direct processing chains together. When several items are eligible, it favors IDs with longer shared contiguous substrings. For example, the three fibers stay together and string follows fiber rope.

## Crafting tiers

Scripts and debug logs use the tiers below. Tiers help order independent recipes without dividing members of the same family into rigid sorting bands.

- **Tier 0**: a material with no production recipe. Repairs do not count as production.
- **Tier 1**: at least one recipe needs only one kind of tier 0 ingredient. Quantity does not matter. A generic quality slot can use any eligible substitute.
- **Tier 2 and above**: a recipe needs different ingredients, has no solid ingredients or requires further processing. Take the lowest available tier for each input slot, then add one to the highest of those values. Mixed recipes and recipes without solid ingredients have a minimum tier of 2. If several recipes are available, use the lowest reachable tier.
- The sorter does not assume a tier for a cycle with no starting source or a recipe with no eligible ingredient for a required slot. Base-game items without a recipe dependency family can still be grouped by purpose.

Tier calculations ignore reusable tools and liquid slots. Quality slots that consume material, such as nails, still count as ingredients. Equipment and tools retain their own visual groups, and their recipe details do not change.

Existing custom `MaterialRecipe` rules still use the original recursive grouping and quantity-based order. Custom visual scripts returning `material-recipe` can still use the old first-tier material families. See the [rule format](RULE-JSON.md).
