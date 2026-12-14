function matches(item, context) {
    // Keep this final branch independent and editable without duplicating the
    // visual classifier's equipment/tool/container predicates.
    if (context.group('./rules/scripts/equipment.js') || context.group('./rules/scripts/tool.js') ||
        context.group('./rules/scripts/container.js') || context.group('./rules/scripts/liquid-container.js') ||
        context.group('./rules/scripts/fallback.js') || context.group('./rules/scripts/vanilla.js')) return false;
    return !item.isRecipeMaterial && !context.group('./rules/scripts/material.js');
}
