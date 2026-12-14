function matches(item) {
    return item.tags.some(tag => tag.trim().toLowerCase() === 'material');
}
