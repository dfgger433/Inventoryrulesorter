// Put source-specific overrides before the generic mod fallback.
function classifyItem(item, context) {
    if (context.group('./rules/scripts/equipment.js')) return 'equipment';
    if (context.group('./rules/scripts/tool.js')) return 'tool';
    if (context.group('./rules/scripts/container.js')) return 'container';
    if (context.group('./rules/scripts/liquid-container.js')) return 'liquid-container';
    if (context.group('./rules/scripts/fallback.js')) return 'fallback';
    if (context.group('./rules/scripts/vanilla.js')) return 'vanilla';
    if (context.group('./rules/scripts/other.js')) return 'other';
    if (item.isRecipeMaterial || context.group('./rules/scripts/material.js')) return 'material';
    return 'other';
}

// Lower scores put two inventory entries closer together. Each distance is 0 to 1.
function score(distance) {
    return 12 * distance('Category')
        + 10 * distance('EquipmentSlot') + 4 * distance('Wearable')
        + 8 * distance('IconName') + 5 * distance('IconAspect')
        + 8 * distance('IconShape') + distance('WearableVisualOffset')
        + 6 * distance('Tags') + 4 * distance('Name')
        + 3 * distance('CraftingQualities') + 2 * distance('CraftingRoles')
        + 3 * distance('AmmoType') + 2 * distance('AmmoMaxRounds')
        + 3 * distance('BatteryType') + 2 * distance('BatteryMaxCharge')
        + 2 * distance('LiquidCapacity') + 2 * distance('LiquidQualities')
        + distance('LiquidContents') + distance('Weight') + 0.4 * distance('Value')
        + 0.3 * distance('ModId') + 0.2 * distance('ModName') + 0.2 * distance('IsVanilla')
        + 0.15 * distance('AmmoRounds') + 0.15 * distance('BatteryCharge')
        + 0.15 * distance('LiquidTotal') + 0.1 * distance('Condition')
        + 0.1 * distance('Count') + 0.05 * distance('RegistryOrder');
}
