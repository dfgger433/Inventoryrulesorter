function matches(item) {
    if (item.isVanilla && item.id.toLowerCase() === 'minifleshrebuilder') return false;
    const tags = item.tags.map(tag => tag.trim().toLowerCase());
    return !tags.includes('material') && (item.category.trim().toLowerCase() === 'tool' || tags.includes('tool'));
}
