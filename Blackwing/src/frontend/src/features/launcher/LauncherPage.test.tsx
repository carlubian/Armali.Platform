import { screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { json, mockFetch, userSession } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

afterEach(() => vi.restoreAllMocks())

const summary = {
  validatedImages: 30412,
  pending: 180,
  processing: 4,
  failed: 0,
  possibleDuplicates: 3,
  tags: { people: 312, places: 288, topics: 1 },
}

describe('LauncherPage', () => {
  it('greets the user, shows the counts, and links the available areas', async () => {
    mockFetch(({ url }) => {
      if (url === '/api/session') return json(userSession)
      if (url === '/api/launcher') return json(summary)
      return undefined
    })

    renderApp('/')

    expect(await screen.findByRole('heading', { name: 'Your images' })).toBeVisible()
    expect(screen.getByText(/Good (morning|afternoon|evening), Lucía/)).toBeVisible()
    expect(
      await screen.findByText('30,412 images, all private to you. Pick where to go.'),
    ).toBeVisible()
    expect(
      screen.getByRole('link', { name: '184 waiting in the queue' }),
    ).toHaveAttribute('href', '/queue')

    const tiles = within(screen.getByRole('list', { name: 'Blackwing areas' }))
    for (const name of [
      'Gallery',
      'People',
      'Places',
      'Topics',
      'Upload',
      'Processing queue',
    ]) {
      expect(tiles.getByRole('heading', { name })).toBeVisible()
    }
    expect(tiles.queryByText('Coming soon')).toBeNull()
    expect(tiles.getByRole('link', { name: /Gallery/ })).toHaveAttribute(
      'href',
      '/gallery',
    )
    expect(tiles.getByText('312 tags')).toBeVisible()
    expect(tiles.getByText('1 tag')).toBeVisible()
    expect(tiles.getByText('184 to tag · 3 possible duplicates')).toBeVisible()
    expect(tiles.getByRole('link', { name: /Upload/ })).toHaveAttribute(
      'href',
      '/upload',
    )
    expect(tiles.getByRole('link', { name: /Processing queue/ })).toHaveAttribute(
      'href',
      '/queue',
    )
    expect(tiles.getByRole('link', { name: /People/ })).toHaveAttribute(
      'href',
      '/tags/people',
    )
    expect(tiles.getByRole('link', { name: /Topics/ })).toHaveAttribute(
      'href',
      '/tags/topics',
    )
  })

  it('still works when the counts are unavailable', async () => {
    mockFetch(({ url }) => (url === '/api/session' ? json(userSession) : undefined))

    renderApp('/')

    expect(
      await screen.findByText('Your collection is private to you. Pick where to go.'),
    ).toBeVisible()
    expect(screen.queryByText(/waiting in the queue/)).not.toBeInTheDocument()
  })
})
