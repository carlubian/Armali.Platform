export const launcher = {
  greeting: {
    morning: 'Good morning, {{name}}',
    afternoon: 'Good afternoon, {{name}}',
    evening: 'Good evening, {{name}}',
  },
  title: 'Your images',
  description: 'Your collection is private to you. Pick where to go.',
  comingSoon: 'Coming soon',
  open: 'Open →',
  sections: 'Blackwing areas',
  tiles: {
    gallery: {
      title: 'Gallery',
      description:
        'Every validated image, newest capture first. Filter by any mix of tags.',
    },
    people: {
      title: 'People',
      description: 'Everyone you have tagged, each with a cover from their images.',
    },
    places: {
      title: 'Places',
      description: 'Cities, beaches and corners of home, browsed as a wall of places.',
    },
    topics: {
      title: 'Topics',
      description: 'Themes and moments — birthdays, hikes, the cat — side by side.',
    },
    upload: {
      title: 'Upload',
      description:
        'Add up to 200 images at once. They wait in the queue until you tag them.',
      meta: 'JPG, PNG, WebP',
    },
    queue: {
      title: 'Processing queue',
      description:
        'Tag each new image, then validate it into the gallery or reject it.',
    },
  },
} as const
