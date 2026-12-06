import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { json, mockFetch, noContent, userSession } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

afterEach(() => vi.restoreAllMocks())

async function fillPasswords(current: string, next: string, confirm: string) {
  const user = userEvent.setup()
  await user.type(await screen.findByLabelText('Current password'), current)
  await user.type(screen.getByLabelText('New password'), next)
  await user.type(screen.getByLabelText('Confirm new password'), confirm)
  await user.click(screen.getByRole('button', { name: 'Change password' }))
}

describe('ProfilePage', () => {
  it('shows the account details', async () => {
    mockFetch(({ url }) => (url === '/api/session' ? json(userSession) : undefined))

    renderApp('/profile')

    expect(await screen.findByRole('heading', { name: 'My profile' })).toBeVisible()
    expect(screen.getByText('@lucia')).toBeVisible()
    expect(screen.getByText('User')).toBeVisible()
  })

  it('changes the password', async () => {
    let body: unknown
    mockFetch(({ method, url, body: sent }) => {
      if (url === '/api/session/password' && method === 'POST') {
        body = sent
        return noContent()
      }
      if (url === '/api/session') return json(userSession)
      return undefined
    })

    renderApp('/profile')
    await fillPasswords('old-password-1', 'new-password-12', 'new-password-12')

    expect(await screen.findByRole('status')).toHaveTextContent('Password changed')
    expect(body).toEqual({
      currentPassword: 'old-password-1',
      newPassword: 'new-password-12',
    })
  })

  it('checks the confirmation and length locally', async () => {
    mockFetch(({ url }) => (url === '/api/session' ? json(userSession) : undefined))

    renderApp('/profile')
    await fillPasswords('old-password-1', 'short', 'different')

    expect(
      await screen.findByText('The new password must contain at least 12 characters.'),
    ).toBeVisible()
    expect(screen.getByText('The passwords do not match.')).toBeVisible()
  })

  it('maps a wrong current password to its field', async () => {
    mockFetch(({ method, url }) => {
      if (url === '/api/session/password' && method === 'POST') {
        return json(
          {
            code: 'request.invalid',
            errors: { currentPassword: ['The current password is incorrect.'] },
          },
          400,
        )
      }
      if (url === '/api/session') return json(userSession)
      return undefined
    })

    renderApp('/profile')
    await fillPasswords('wrong-password', 'new-password-12', 'new-password-12')

    expect(await screen.findByText('The current password is incorrect.')).toBeVisible()
  })
})
