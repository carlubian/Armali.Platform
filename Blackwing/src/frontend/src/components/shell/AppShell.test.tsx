import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import {
  adminSession,
  json,
  mockFetch,
  noContent,
  userSession,
} from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

afterEach(() => vi.restoreAllMocks())

describe('AppShell', () => {
  it('shows the accounts link to administrators', async () => {
    mockFetch(({ url }) => (url === '/api/session' ? json(adminSession) : undefined))

    renderApp('/')

    const banner = await screen.findByRole('banner')
    expect(within(banner).getByRole('button', { name: 'Accounts' })).toBeVisible()
    expect(within(banner).getByRole('button', { name: 'My profile' })).toBeVisible()
    expect(within(banner).getByRole('img', { name: 'Carlos' })).toBeVisible()
  })

  it('hides the accounts link from regular users', async () => {
    mockFetch(({ url }) => (url === '/api/session' ? json(userSession) : undefined))

    renderApp('/')

    const banner = await screen.findByRole('banner')
    expect(within(banner).queryByRole('button', { name: 'Accounts' })).toBeNull()
  })

  it('signs out and returns to the login page', async () => {
    let signedIn = true
    mockFetch(({ method, url }) => {
      if (url === '/api/session' && method === 'DELETE') {
        signedIn = false
        return noContent()
      }
      if (url === '/api/session') return signedIn ? json(userSession) : json({}, 401)
      return undefined
    })
    const user = userEvent.setup()

    renderApp('/')
    await user.click(await screen.findByRole('button', { name: 'Sign out' }))

    expect(await screen.findByRole('heading', { name: 'Welcome back' })).toBeVisible()
    expect(window.location.pathname).toBe('/login')
  })
})
