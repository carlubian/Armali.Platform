import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { json, mockFetch, userSession } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

import type { TagCard, TagDeletionPreview, TagList } from './api'

afterEach(() => vi.restoreAllMocks())

function card(
  id: string,
  name: string,
  initial: string,
  overrides: Partial<TagCard> = {},
): TagCard {
  return {
    id,
    category: 'People',
    name,
    initial,
    imageCount: 3,
    starCount: 0,
    starredToday: false,
    coverImageId: `img-${id}`,
    ...overrides,
  }
}

const alvaro = card('alvaro', 'Álvaro', 'A', { imageCount: 31, starCount: 1 })
const ana = card('ana', 'Ana', 'A', { imageCount: 212, starCount: 15 })
const amaia = card('amaia', 'Amaia', 'A', { imageCount: 0, coverImageId: null })
const beatriz = card('beatriz', 'Beatriz', 'B', { starCount: 5 })
const crew = card('crew', '2024 crew', '#')
const people = [alvaro, amaia, ana, beatriz, crew]

function list(items: TagCard[]): TagList {
  const letters = [...'ABCDEFGHIJKLMNOPQRSTUVWXYZ', '#'].map((letter) => ({
    letter,
    count: items.filter((item) => item.initial === letter).length,
  }))
  return { items, letters, categories: { people: 5, places: 2, topics: 0 } }
}

const alvaroPreview: TagDeletionPreview = {
  id: 'alvaro',
  category: 'People',
  name: 'Álvaro',
  imageCount: 31,
  starCount: 1,
  stayCount: 28,
  requeueCount: 3,
  requeuePreviewIds: ['i1', 'i2', 'i3'],
}

interface Call {
  method: string
  url: string
  body: unknown
}

function backend(calls: Call[], items: TagCard[] = people) {
  return mockFetch(({ method, url, body }) => {
    calls.push({ method, url, body })
    if (url === '/api/session') return json(userSession)
    if (method === 'GET' && url.startsWith('/api/tags?')) {
      const params = new URLSearchParams(url.split('?')[1])
      const sorted =
        params.get('sort') === 'stars'
          ? [...items].sort((a, b) => b.starCount - a.starCount)
          : items
      return json(list(sorted))
    }
    if (url === '/api/tags/alvaro/deletion') return json(alvaroPreview)
    if (method === 'PUT' && url === '/api/tags/ana/star')
      return json({ id: 'ana', starCount: 16, starredToday: true })
    if (method === 'DELETE' && url === '/api/tags/alvaro') return json({ requeued: 3 })
    if (method === 'PATCH' && url === '/api/tags/alvaro')
      return json(
        {
          title: 'Conflict',
          status: 409,
          code: 'tag.name_taken',
          existingTagId: 'ana',
          existingTagName: 'Ana',
        },
        409,
      )
    if (url.startsWith('/api/tags/search')) return json([ana, beatriz])
    if (method === 'POST' && url === '/api/tags/alvaro/merge')
      return json({
        id: 'ana',
        category: 'People',
        name: 'Ana',
        imageCount: 240,
        starCount: 16,
      })
    return undefined
  })
}

describe('TagsPage', () => {
  it('groups tags by initial with a letter bar, counts, covers, and stars', async () => {
    const user = userEvent.setup()
    const calls: Call[] = []
    backend(calls)

    renderApp('/tags/people')

    expect(await screen.findByRole('heading', { name: 'Álvaro' })).toBeVisible()
    expect(screen.getByRole('heading', { level: 1, name: 'People' })).toBeVisible()
    expect(screen.getByRole('tab', { name: /^People\s*5$/ })).toHaveAttribute(
      'aria-selected',
      'true',
    )

    const letters = within(screen.getByRole('navigation', { name: 'Jump to letter' }))
    expect(letters.getByRole('button', { name: 'Jump to A' })).toBeEnabled()
    expect(letters.getByRole('button', { name: 'Jump to C' })).toBeDisabled()
    expect(
      letters.getByRole('button', { name: 'Names that do not start with a letter' }),
    ).toBeEnabled()

    const sectionA = screen.getByRole('region', { name: 'A' })
    expect(within(sectionA).getByText('3 people')).toBeVisible()
    expect(within(sectionA).getByText('No images yet')).toBeVisible()
    expect(within(sectionA).getByText('212 images')).toBeVisible()
    expect(screen.getByRole('region', { name: '#' })).toHaveTextContent('2024 crew')

    await user.click(screen.getByRole('button', { name: 'Give Ana a star today' }))
    expect(
      await screen.findAllByRole('button', { name: 'Starred today. Undo' }),
    ).toHaveLength(1)
    expect(
      calls.some((call) => call.method === 'PUT' && call.url === '/api/tags/ana/star'),
    ).toBe(true)
  })

  it('sorts by stars as one grid without letters', async () => {
    const user = userEvent.setup()
    backend([])

    renderApp('/tags/people')
    await screen.findByRole('heading', { name: 'Álvaro' })

    await user.click(screen.getByRole('tab', { name: 'Most starred' }))

    await waitFor(() =>
      expect(
        screen.queryByRole('navigation', { name: 'Jump to letter' }),
      ).not.toBeInTheDocument(),
    )
    const names = screen
      .getAllByRole('heading', { level: 3 })
      .map((heading) => heading.textContent)
    expect(names.slice(0, 3)).toEqual(['Ana', 'Beatriz', 'Álvaro'])
  })

  it('previews and deletes a tag, reporting the images sent back to the queue', async () => {
    const user = userEvent.setup()
    const calls: Call[] = []
    backend(calls)

    renderApp('/tags/people')
    await user.click(
      await screen.findByRole('button', { name: 'More actions for Álvaro' }),
    )
    const menu = screen.getByRole('menu', { name: 'More actions for Álvaro' })
    expect(
      await within(menu).findByText(
        '3 images have no other tag and go back to the queue',
      ),
    ).toBeVisible()

    await user.click(within(menu).getByRole('menuitem', { name: /Delete…/ }))
    const dialog = await screen.findByRole('alertdialog', { name: 'Delete “Álvaro”?' })
    expect(
      await within(dialog).findByText(
        'Álvaro is on 31 images and has 1 star. The tag and its stars go away for good.',
      ),
    ).toBeVisible()
    expect(within(dialog).getByText('28')).toBeVisible()
    expect(
      within(dialog).getByText('have no other tag, so they go back to the queue'),
    ).toBeVisible()

    await user.click(within(dialog).getByRole('button', { name: 'Delete tag' }))
    expect(
      await screen.findByText('Deleted “Álvaro”. 3 images went back to the queue.'),
    ).toBeVisible()
    expect(
      calls.some((call) => call.method === 'DELETE' && call.url === '/api/tags/alvaro'),
    ).toBe(true)
  })

  it('offers a merge when a rename hits an existing name', async () => {
    const user = userEvent.setup()
    const calls: Call[] = []
    backend(calls)

    renderApp('/tags/people')
    await user.click(
      await screen.findByRole('button', { name: 'More actions for Álvaro' }),
    )
    await user.click(screen.getByRole('menuitem', { name: 'Rename' }))

    const rename = await screen.findByRole('dialog', { name: 'Rename “Álvaro”' })
    const field = within(rename).getByLabelText('Name')
    await user.clear(field)
    await user.type(field, 'ana')
    await user.click(within(rename).getByRole('button', { name: 'Rename' }))

    expect(
      await within(rename).findByText('“Ana” already exists in People.'),
    ).toBeVisible()
    await user.click(
      within(rename).getByRole('button', { name: 'Merge into “Ana” instead…' }),
    )

    const merge = await screen.findByRole('dialog', { name: 'Merge “Álvaro”' })
    expect(within(merge).getByText('Merging into “Ana”.')).toBeVisible()
    await user.click(within(merge).getByRole('button', { name: 'Merge' }))

    expect(await screen.findByText('Merged “Álvaro” into “Ana”.')).toBeVisible()
    const mergeCall = calls.find((call) => call.url === '/api/tags/alvaro/merge')
    expect(mergeCall?.body).toEqual({ targetTagId: 'ana' })
  })

  it('shows not found for an unknown category', async () => {
    backend([])
    renderApp('/tags/animals')
    expect(await screen.findByText("We can't find that page")).toBeVisible()
  })
})
