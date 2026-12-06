import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { adminSession, json, mockFetch, noContent } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

afterEach(() => vi.restoreAllMocks())

describe('LoginPage', () => {
  it('redirects anonymous visitors to the login page', async () => {
    mockFetch(({ url }) => (url === '/api/session' ? json({}, 401) : undefined))

    renderApp('/')

    expect(await screen.findByRole('heading', { name: 'Welcome back' })).toBeVisible()
    expect(window.location.pathname).toBe('/login')
  })

  it('signs in and lands on the launcher', async () => {
    let signedIn = false
    const fetchMock = mockFetch(({ method, url }) => {
      if (url === '/api/session' && method === 'POST') {
        signedIn = true
        return noContent()
      }
      if (url === '/api/session') return signedIn ? json(adminSession) : json({}, 401)
      return undefined
    })
    const user = userEvent.setup()

    renderApp('/login')
    await user.type(await screen.findByLabelText('Username'), 'carlos')
    await user.type(screen.getByLabelText('Password'), 'a-long-password')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('heading', { name: 'Your images' })).toBeVisible()
    expect(window.location.pathname).toBe('/')
    const login = fetchMock.mock.calls.find(
      ([input, init]) => input === '/api/session' && init?.method === 'POST',
    )
    expect(new Headers(login?.[1]?.headers).get('X-CSRF-TOKEN')).toBe('token')
  })

  it('reports invalid credentials without saying which one is wrong', async () => {
    mockFetch(({ method, url }) => {
      if (url === '/api/session' && method === 'POST') {
        return json({ code: 'authentication.failed' }, 401)
      }
      if (url === '/api/session') return json({}, 401)
      return undefined
    })
    const user = userEvent.setup()

    renderApp('/login')
    await user.type(await screen.findByLabelText('Username'), 'carlos')
    await user.type(screen.getByLabelText('Password'), 'wrong-password')
    await user.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Check your username and password',
    )
    await waitFor(() => expect(screen.getByLabelText('Username')).toHaveFocus())
  })

  it('validates required fields before calling the server', async () => {
    const fetchMock = mockFetch(({ url }) =>
      url === '/api/session' ? json({}, 401) : undefined,
    )
    const user = userEvent.setup()

    renderApp('/login')
    await user.click(await screen.findByRole('button', { name: 'Sign in' }))

    expect(await screen.findByText('Enter your username.')).toBeVisible()
    expect(screen.getByText('Enter your password.')).toBeVisible()
    expect(
      fetchMock.mock.calls.filter(([, init]) => init?.method === 'POST'),
    ).toHaveLength(0)
  })
})
