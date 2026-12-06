import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import type { Account } from '@/app/api/accounts'
import { adminSession, json, mockFetch, noContent } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

afterEach(() => vi.restoreAllMocks())

const carlos: Account = {
  id: 1,
  userName: 'carlos',
  displayName: 'Carlos',
  role: 'Admin',
  createdAt: '2026-12-01T10:00:00Z',
}
const lucia: Account = {
  id: 2,
  userName: 'lucia',
  displayName: 'Lucía',
  role: 'User',
  createdAt: '2026-12-05T10:00:00Z',
}

function backend(fixtures: Account[]) {
  // Copies, so one test's edits never leak into the next.
  const accounts = fixtures.map((account) => ({ ...account }))
  const requests: { method: string; url: string; body: unknown }[] = []
  const fetchMock = mockFetch((request) => {
    requests.push(request)
    const { method, url, body } = request
    if (url === '/api/session') return json(adminSession)
    if (url === '/api/accounts' && method === 'GET') return json(accounts)
    if (url === '/api/accounts' && method === 'POST') {
      const created = {
        ...(body as Account),
        id: 3,
        displayName: (body as Account).userName,
      }
      accounts.push({ ...created, createdAt: '2026-12-06T10:00:00Z' })
      return json(created, 201)
    }
    const match = /^\/api\/accounts\/(\d+)(\/password)?$/.exec(url)
    if (match != null) {
      const id = Number(match[1])
      if (method === 'DELETE') {
        accounts.splice(
          accounts.findIndex((account) => account.id === id),
          1,
        )
        return noContent()
      }
      if (match[2] != null) return noContent()
      if (method === 'PUT') {
        const account = accounts.find((candidate) => candidate.id === id)!
        Object.assign(account, body)
        return json(account)
      }
    }
    return undefined
  })
  return { fetchMock, requests }
}

describe('AccountsPage', () => {
  it('lists accounts and locks deleting your own', async () => {
    backend([carlos, lucia])

    renderApp('/admin/accounts')

    const list = await screen.findByRole('list', { name: 'Accounts' })
    const items = within(list).getAllByRole('listitem')
    expect(items).toHaveLength(2)
    expect(within(items[0]).getByText('You')).toBeVisible()
    expect(
      within(items[0]).getByRole('button', { name: 'Delete carlos' }),
    ).toBeDisabled()
    expect(within(items[1]).getByRole('button', { name: 'Delete lucia' })).toBeEnabled()
    expect(within(items[1]).getByText('Joined 05 Dec 2026')).toBeVisible()
  })

  it('creates an account', async () => {
    const { requests } = backend([carlos])
    const user = userEvent.setup()

    renderApp('/admin/accounts')
    await user.click(await screen.findByRole('button', { name: 'New account' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText('Username'), 'pablo')
    await user.type(
      within(dialog).getByLabelText('Initial password'),
      'a-strong-password',
    )
    await user.selectOptions(within(dialog).getByLabelText('Role'), 'Admin')
    await user.click(within(dialog).getByRole('button', { name: 'Create account' }))

    expect(await screen.findByRole('status')).toHaveTextContent(
      'pablo can now sign in.',
    )
    expect(requests).toContainEqual({
      method: 'POST',
      url: '/api/accounts',
      body: { userName: 'pablo', password: 'a-strong-password', role: 'Admin' },
    })
    expect(await screen.findByText('@pablo')).toBeVisible()
  })

  it('shows a taken username on its field', async () => {
    mockFetch(({ method, url }) => {
      if (url === '/api/session') return json(adminSession)
      if (url === '/api/accounts' && method === 'GET') return json([carlos])
      if (url === '/api/accounts' && method === 'POST') {
        return json({ code: 'account.duplicate_user_name' }, 409)
      }
      return undefined
    })
    const user = userEvent.setup()

    renderApp('/admin/accounts')
    await user.click(await screen.findByRole('button', { name: 'New account' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText('Username'), 'carlos')
    await user.type(
      within(dialog).getByLabelText('Initial password'),
      'a-strong-password',
    )
    await user.click(within(dialog).getByRole('button', { name: 'Create account' }))

    expect(
      await within(dialog).findByText('An account with this username already exists.'),
    ).toBeVisible()
  })

  it('renames an account and keeps your own role locked', async () => {
    const { requests } = backend([carlos, lucia])
    const user = userEvent.setup()

    renderApp('/admin/accounts')
    await user.click(await screen.findByRole('button', { name: 'Edit carlos' }))
    let dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Role')).toBeDisabled()
    await user.click(within(dialog).getByRole('button', { name: 'Cancel' }))

    await user.click(screen.getByRole('button', { name: 'Edit lucia' }))
    dialog = await screen.findByRole('dialog')
    const name = within(dialog).getByLabelText('Display name')
    await user.clear(name)
    await user.type(name, 'Lucía G.')
    await user.click(within(dialog).getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Lucía G. was updated.')
    expect(requests).toContainEqual({
      method: 'PUT',
      url: '/api/accounts/2',
      body: { displayName: 'Lucía G.', role: 'User' },
    })
  })

  it('resets a password after confirming it', async () => {
    const { requests } = backend([carlos, lucia])
    const user = userEvent.setup()

    renderApp('/admin/accounts')
    await user.click(
      await screen.findByRole('button', { name: 'Reset password lucia' }),
    )
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText('New password'), 'another-password')
    await user.type(
      within(dialog).getByLabelText('Confirm new password'),
      'mismatch-here',
    )
    await user.click(within(dialog).getByRole('button', { name: 'Reset password' }))
    expect(await within(dialog).findByText('The passwords do not match.')).toBeVisible()

    await user.clear(within(dialog).getByLabelText('Confirm new password'))
    await user.type(
      within(dialog).getByLabelText('Confirm new password'),
      'another-password',
    )
    await user.click(within(dialog).getByRole('button', { name: 'Reset password' }))

    expect(await screen.findByRole('status')).toHaveTextContent(
      "Lucía's password was reset.",
    )
    expect(requests).toContainEqual({
      method: 'POST',
      url: '/api/accounts/2/password',
      body: { newPassword: 'another-password' },
    })
  })

  it('deletes an account after confirmation', async () => {
    backend([carlos, lucia])
    const user = userEvent.setup()

    renderApp('/admin/accounts')
    await user.click(await screen.findByRole('button', { name: 'Delete lucia' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText(/cannot be undone/)).toBeVisible()
    await user.click(within(dialog).getByRole('button', { name: 'Delete account' }))

    expect(await screen.findByText('Lucía was deleted.')).toBeVisible()
    await waitFor(() => expect(screen.queryByText('@lucia')).toBeNull())
  })
})
