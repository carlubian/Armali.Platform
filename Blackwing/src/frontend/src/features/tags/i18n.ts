export const tags = {
  categories: {
    People: 'People',
    Places: 'Places',
    Topics: 'Topics',
  },
  placeholders: {
    People: 'Add a person…',
    Places: 'Add a place…',
    Topics: 'Add a topic…',
  },
  input: {
    remove: 'Remove {{name}}',
    pinned: 'pinned',
    suggestions: '{{category}} suggestions',
    create: 'Create “{{name}}” in {{category}}',
    usedAgo_one: 'used on the last image',
    usedAgo_other: 'used {{count}} images ago',
    imageCount_one: '{{formatted}} image',
    imageCount_other: '{{formatted}} images',
    invalidName: 'A tag name needs 1 to {{max}} characters.',
    createFailed: 'The tag could not be created. Try again.',
  },
} as const
