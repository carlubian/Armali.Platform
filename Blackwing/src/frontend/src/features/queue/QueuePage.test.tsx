import { act, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import type { Tag } from '@/features/tags/api'
import { json, mockFetch, noContent, userSession } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

import type { QueueImage } from './api'

function image(index: number, overrides: Partial<QueueImage> = {}): QueueImage {
  return {
    id: `00000000-0000-7000-8000-00000000000${index}`,
    status: 'Pending',
    fileName: `IMG_${index}.jpg`,
    contentType: 'image/jpeg',
    sizeBytes: 4_200_000,
    width: 4032,
    height: 3024,
    capturedAt: '2025-08-14T17:42:00Z',
    uploadedAt: '2026-12-01T10:00:00Z',
    validatedAt: null,
    queueSeq: index,
    duplicate: null,
    tags: [],
    ...overrides,
  }
}

const sara: Tag = {
  id: 'tag-sara',
  category: 'People',
  name: 'Sara',
  imageCount: 12,
  starCount: 1,
}
const lucia: Tag = {
  id: 'tag-lucia',
  category: 'People',
  name: 'Lucía',
  imageCount: 3,
  starCount: 0,
}
const asturias: Tag = {
  id: 'tag-asturias',
  category: 'Places',
  name: 'Asturias',
  imageCount: 40,
  starCount: 2,
}
const allTags = [sara, lucia, asturias]

interface Backend {
  items: QueueImage[]
  failed?: number
  calls: { method: string; url: string; body: unknown }[]
}

function backend(state: Backend) {
  return mockFetch(({ method, url, body }) => {
    state.calls.push({ method, url, body })
    if (url === '/api/session') return json(userSession)
    if (url.startsWith('/api/images/queue')) {
      const params = new URLSearchParams(url.split('?')[1])
      const after = Number(params.get('after') ?? -1)
      const items = state.items.filter((item) => item.queueSeq > after)
      return json({
        items,
        nextCursor: null,
        remaining: state.items.length,
        failed: state.failed ?? 0,
      })
    }
    if (url.startsWith('/api/tags/search')) {
      const params = new URLSearchParams(url.split('?')[1])
      const q = (params.get('q') ?? '').toLowerCase()
      return json(
        allTags.filter(
          (tag) =>
            tag.category === params.get('category') &&
            tag.name.toLowerCase().startsWith(q),
        ),
      )
    }
    if (url === '/api/tags' && method === 'POST') {
      const request = body as { category: Tag['category']; name: string }
      return json(
        { id: `tag-${request.name}`, imageCount: 0, starCount: 0, ...request },
        201,
      )
    }
    const decision = /\/api\/images\/([^/]+)\/(validate|reject|restore)$/.exec(url)
    if (decision !== null && method === 'POST') {
      if (decision[2] !== 'restore')
        state.items = state.items.filter((item) => item.id !== decision[1])
      return noContent()
    }
    if (url === '/api/images/failed' && method === 'GET')
      return json(
        (state.failed ?? 0) === 0
          ? []
          : [
              {
                id: 'failed-1',
                fileName: 'broken.jpg',
                sizeBytes: 2048,
                failureReason: 'The file is not a readable image.',
                uploadedAt: '2026-12-01T10:00:00Z',
              },
            ],
      )
    if (url === '/api/images/failed' && method === 'DELETE') {
      state.failed = 0
      return noContent()
    }
    if (url.startsWith('/api/images/') && method === 'GET') {
      const id = url.split('/')[3]
      const found = [...state.items, other].find((item) => item.id === id)
      return found === undefined
        ? json({ code: 'resource.not_found' }, 404)
        : json(found)
    }
    return undefined
  })
}

const other = image(9, {
  status: 'Validated',
  fileName: 'IMG_9.jpg',
  validatedAt: '2024-03-03T12:00:00Z',
  tags: [asturias],
})

function posted(state: Backend, suffix: string) {
  return state.calls.filter(
    (call) => call.method === 'POST' && call.url.endsWith(suffix),
  )
}

async function addTag(input: HTMLElement, text: string) {
  await userEvent.type(input, text)
  await screen.findByRole('option', { name: new RegExp(text, 'i') })
  await userEvent.keyboard('{Enter}')
}

beforeEach(() => window.sessionStorage.clear())
afterEach(() => vi.restoreAllMocks())

describe('QueuePage', () => {
  it('blocks validation without tags, then tags and validates with the keyboard', async () => {
    const state: Backend = { items: [image(1), image(2)], calls: [] }
    backend(state)
    renderApp('/queue')

    expect(await screen.findByRole('heading', { name: 'IMG_1.jpg' })).toBeVisible()
    expect(
      screen.getByText(/Captured 14 Aug 2025, 19:42 · 4032 × 3024 · 4 MB/),
    ).toBeVisible()
    expect(screen.getByText('of 2 done')).toBeVisible()

    const people = screen.getByRole('combobox', { name: 'People' })
    people.focus()
    await userEvent.keyboard('{Control>}{Enter}{/Control}')
    expect(screen.getByRole('alert')).toHaveTextContent(
      'Not validated yet — this image has no tags.',
    )
    expect(people).toHaveFocus()
    expect(posted(state, '/validate')).toHaveLength(0)

    await addTag(people, 'sa')
    expect(screen.getByText('Sara')).toBeVisible()
    expect(screen.queryByText(/Not validated yet/)).not.toBeInTheDocument()

    await userEvent.keyboard('{Tab}')
    const places = screen.getByRole('combobox', { name: 'Places' })
    expect(places).toHaveFocus()
    await addTag(places, 'ast')

    await userEvent.keyboard('{Control>}{Enter}{/Control}')
    expect(await screen.findByRole('heading', { name: 'IMG_2.jpg' })).toBeVisible()
    expect(posted(state, '/validate')[0].body).toEqual({
      tagIds: ['tag-sara', 'tag-asturias'],
    })
    expect(
      screen.getByRole('progressbar', { name: 'Session progress' }),
    ).toHaveAttribute('aria-valuenow', '1')

    // Copy from previous, and recently used tags rank first.
    await waitFor(() =>
      expect(screen.getByRole('combobox', { name: 'People' })).toHaveFocus(),
    )
    await userEvent.keyboard('{Control>}d{/Control}')
    const panel = screen.getByRole('complementary', { name: 'Tags for this image' })
    expect(within(panel).getAllByText('Sara').length).toBeGreaterThan(0)
    expect(within(panel).getAllByText('Asturias').length).toBeGreaterThan(0)

    // Tab moves between category inputs, never onto chip buttons.
    await userEvent.keyboard('{Tab}')
    expect(screen.getByRole('combobox', { name: 'Places' })).toHaveFocus()
    await userEvent.keyboard('{Backspace}')
    expect(within(panel).queryByText('Asturias')).not.toBeInTheDocument()
  })

  it('suggests recent tags first and creates a missing one inline', async () => {
    const state: Backend = { items: [image(1), image(2)], calls: [] }
    backend(state)
    renderApp('/queue')

    const people = await screen.findByRole('combobox', { name: 'People' })
    await addTag(people, 'luc')
    await userEvent.keyboard('{Control>}{Enter}{/Control}')
    await screen.findByRole('heading', { name: 'IMG_2.jpg' })

    const next = screen.getByRole('combobox', { name: 'People' })
    await userEvent.type(next, 'l')
    const options = await screen.findAllByRole('option')
    expect(options[0]).toHaveTextContent('Lucía')
    expect(options[0]).toHaveTextContent('used on the last image')

    await userEvent.type(next, 'uis')
    const create = await screen.findByRole('option', {
      name: /Create “luis” in People/,
    })
    expect(create).toBeVisible()
    await userEvent.keyboard('{ArrowDown}{Enter}')
    // Added as a new tag, focus kept, but nothing created until validation.
    expect(await screen.findByRole('button', { name: 'Remove luis' })).toBeVisible()
    expect(screen.getByText('new')).toBeVisible()
    expect(next).toHaveFocus()
    expect(posted(state, '/api/tags')).toHaveLength(0)

    // A typo removed before validating never reaches the server.
    await userEvent.type(next, 'lusi')
    await userEvent.click(
      await screen.findByRole('option', { name: /Create “lusi” in People/ }),
    )
    expect(next).toHaveFocus()
    await userEvent.keyboard('{Backspace}')
    expect(screen.queryByRole('button', { name: 'Remove lusi' })).toBeNull()

    await userEvent.keyboard('{Control>}{Enter}{/Control}')
    await waitFor(() =>
      expect(posted(state, `${image(2).id}/validate`)).toHaveLength(1),
    )
    expect(posted(state, '/api/tags').map((call) => call.body)).toEqual([
      { category: 'People', name: 'luis' },
    ])
    expect(posted(state, `${image(2).id}/validate`)[0].body).toEqual({
      tagIds: ['tag-luis'],
    })
  })

  it('rejects with an undo toast and restores with Ctrl+Z', async () => {
    const state: Backend = { items: [image(1), image(2)], calls: [] }
    backend(state)
    renderApp('/queue')

    await screen.findByRole('heading', { name: 'IMG_1.jpg' })
    screen.getByRole('combobox', { name: 'People' }).focus()
    await userEvent.keyboard('{Control>}{Delete}{/Control}')

    expect(await screen.findByRole('heading', { name: 'IMG_2.jpg' })).toBeVisible()
    expect(screen.getByText('IMG_1.jpg rejected')).toBeVisible()
    expect(posted(state, `${image(1).id}/reject`)).toHaveLength(1)

    await userEvent.keyboard('{Control>}z{/Control}')
    expect(await screen.findByRole('heading', { name: 'IMG_1.jpg' })).toBeVisible()
    expect(posted(state, `${image(1).id}/restore`)).toHaveLength(1)
    expect(screen.queryByText('IMG_1.jpg rejected')).not.toBeInTheDocument()
  })

  it('skips with Alt+arrows and pins the last tag with Alt+P', async () => {
    const state: Backend = { items: [image(1), image(2), image(3)], calls: [] }
    backend(state)
    renderApp('/queue')

    const people = await screen.findByRole('combobox', { name: 'People' })
    await addTag(people, 'sa')
    await userEvent.keyboard('{Alt>}p{/Alt}')
    expect(screen.getByText(/Sara is added to every new image/)).toBeVisible()

    await userEvent.keyboard('{Alt>}{ArrowRight}{/Alt}')
    expect(await screen.findByRole('heading', { name: 'IMG_2.jpg' })).toBeVisible()
    expect(screen.getByRole('button', { name: 'Remove Sara' })).toBeVisible()
    expect(screen.getByText('pinned')).toBeVisible()

    await userEvent.keyboard('{Alt>}{ArrowLeft}{/Alt}')
    expect(await screen.findByRole('heading', { name: 'IMG_1.jpg' })).toBeVisible()
    expect(posted(state, '/validate')).toHaveLength(0)
  })

  it('flags a duplicate, compares it, and discards it', async () => {
    const duplicate = image(1, {
      duplicate: {
        imageId: other.id,
        status: 'Validated',
        validatedAt: other.validatedAt,
      },
    })
    const state: Backend = { items: [duplicate, image(2)], calls: [] }
    backend(state)
    renderApp('/queue')

    expect(await screen.findByText('Possible duplicate')).toBeVisible()
    expect(
      screen.getByText(
        'Same file as an image already in your gallery, validated on 03 Mar 2024.',
      ),
    ).toBeVisible()

    await userEvent.click(screen.getByRole('button', { name: 'Compare' }))
    const dialog = await screen.findByRole('dialog', { name: 'Compare duplicates' })
    expect(await within(dialog).findByText('In your gallery')).toBeVisible()
    expect(within(dialog).getByText('Asturias')).toBeVisible()

    await userEvent.click(
      within(dialog).getByRole('button', { name: 'Discard this one' }),
    )
    expect(await screen.findByRole('heading', { name: 'IMG_2.jpg' })).toBeVisible()
    expect(posted(state, `${duplicate.id}/reject`)).toHaveLength(1)
  })

  it('lists failed images apart and discards them', async () => {
    const state: Backend = { items: [image(1)], failed: 1, calls: [] }
    backend(state)
    renderApp('/queue')

    expect(await screen.findByText('1 image could not be processed')).toBeVisible()
    await userEvent.click(screen.getByRole('button', { name: 'Show' }))
    expect(await screen.findByText('broken.jpg')).toBeVisible()
    expect(screen.getByText(/The file is not a readable image/)).toBeVisible()

    await userEvent.click(screen.getByRole('button', { name: 'Discard all' }))
    await waitFor(() =>
      expect(
        screen.queryByText('1 image could not be processed'),
      ).not.toBeInTheDocument(),
    )
  })

  it('says when everything is done', async () => {
    backend({ items: [], calls: [] })
    renderApp('/queue')

    expect(await screen.findByRole('heading', { name: 'All caught up' })).toBeVisible()
    await act(async () => {})
  })
})
