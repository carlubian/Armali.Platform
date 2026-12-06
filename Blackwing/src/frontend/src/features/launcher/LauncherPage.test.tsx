import { screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { json, mockFetch, userSession } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

afterEach(() => vi.restoreAllMocks())

describe('LauncherPage', () => {
  it('greets the user and lists the upcoming areas', async () => {
    mockFetch(({ url }) => (url === '/api/session' ? json(userSession) : undefined))

    renderApp('/')

    expect(await screen.findByRole('heading', { name: 'Your images' })).toBeVisible()
    expect(screen.getByText(/Good (morning|afternoon|evening), Lucía/)).toBeVisible()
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
    expect(tiles.getAllByText('Coming soon')).toHaveLength(5)
    expect(tiles.getByRole('link', { name: /Upload/ })).toHaveAttribute(
      'href',
      '/upload',
    )
  })
})
