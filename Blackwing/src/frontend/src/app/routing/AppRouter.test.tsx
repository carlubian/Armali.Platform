import { screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { json, mockFetch, userSession } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

afterEach(() => vi.restoreAllMocks())

describe('AppRouter', () => {
  it('shows a not-found screen for unknown routes', async () => {
    mockFetch(({ url }) => (url === '/api/session' ? json(userSession) : undefined))

    renderApp('/no-such-page')

    expect(
      await screen.findByRole('heading', { name: "We can't find that page" }),
    ).toBeVisible()
  })

  it('denies the accounts page to regular users', async () => {
    mockFetch(({ url }) => (url === '/api/session' ? json(userSession) : undefined))

    renderApp('/admin/accounts')

    expect(
      await screen.findByRole('heading', { name: 'This area is for administrators' }),
    ).toBeVisible()
  })

  it('shows the unavailable screen when the server cannot be reached', async () => {
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('Failed to fetch'))

    renderApp('/')

    expect(
      await screen.findByRole('heading', { name: "Blackwing can't reach the server" }),
    ).toBeVisible()
  })
})
