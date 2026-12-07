import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import type { Tag } from '@/features/tags/api'
import { json, mockFetch, noContent, userSession } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

import type {
  GalleryImage,
  GalleryImageDetail,
  GalleryPosition,
  GallerySummary,
  ImageTag,
} from './api'

afterEach(() => vi.restoreAllMocks())

const sara: Tag = {
  id: 'sara',
  category: 'People',
  name: 'Sara',
  imageCount: 2,
  starCount: 14,
}
const lucia: Tag = {
  id: 'lucia',
  category: 'People',
  name: 'Lucía',
  imageCount: 9,
  starCount: 3,
}
const asturias: Tag = {
  id: 'asturias',
  category: 'Places',
  name: 'Asturias',
  imageCount: 6,
  starCount: 6,
}
const beach: Tag = {
  id: 'beach',
  category: 'Topics',
  name: 'Beach',
  imageCount: 4,
  starCount: 0,
}

const images: GalleryImage[] = [
  {
    id: 'img1',
    width: 300,
    height: 200,
    effectiveAt: '2025-08-14T17:42:00Z',
    month: '2025-08',
  },
  {
    id: 'img2',
    width: 300,
    height: 200,
    effectiveAt: '2025-08-02T10:00:00Z',
    month: '2025-08',
  },
  {
    id: 'img3',
    width: 300,
    height: 200,
    effectiveAt: '2025-07-20T10:00:00Z',
    month: '2025-07',
  },
]

function imageTag(tag: Tag, starredToday = false): ImageTag {
  return { ...tag, starredToday }
}

function detail(id: string, tags: ImageTag[]): GalleryImageDetail {
  return {
    id,
    status: 'Validated',
    fileName: `${id}.jpg`,
    contentType: 'image/jpeg',
    sizeBytes: 4_200_000,
    width: 3000,
    height: 2000,
    capturedAt: '2025-08-14T17:42:00Z',
    uploadedAt: '2025-08-20T10:00:00Z',
    validatedAt: '2025-08-21T10:00:00Z',
    queueSeq: 1,
    duplicate: null,
    tags,
  }
}

interface Call {
  method: string
  url: string
  body: unknown
}

const knownTags = [sara, lucia, asturias, beach]

function filterOf(url: string): string[] {
  return new URLSearchParams(url.split('?')[1] ?? '').getAll('tag')
}

/** A gallery of three images; every filter returns the images carrying all its tags. */
function backend(calls: Call[]) {
  const tagsOf: Record<string, ImageTag[]> = {
    img1: [imageTag(sara, true), imageTag(lucia), imageTag(asturias)],
    img2: [imageTag(sara), imageTag(asturias), imageTag(beach)],
    img3: [imageTag(lucia)],
  }
  const matching = (tags: string[]) =>
    images.filter((image) =>
      tags.every((tag) => tagsOf[image.id].some((entry) => entry.id === tag)),
    )
  return mockFetch(({ method, url, body }) => {
    calls.push({ method, url, body })
    if (url === '/api/session') return json(userSession)
    const path = url.split('?')[0]
    const tags = filterOf(url)
    if (path === '/api/images/gallery')
      return json({ items: matching(tags), nextCursor: null })
    if (path === '/api/images/gallery/summary') {
      const found = matching(tags)
      const summary: GallerySummary = {
        total: found.length,
        months: [
          {
            year: 2025,
            month: 8,
            count: found.filter((i) => i.month === '2025-08').length,
          },
          {
            year: 2025,
            month: 7,
            count: found.filter((i) => i.month === '2025-07').length,
          },
        ].filter((month) => month.count > 0),
        tags: knownTags.filter((tag) => tags.includes(tag.id)),
      }
      return json(summary)
    }
    if (path === '/api/images/gallery/facets') {
      const params = new URLSearchParams(url.split('?')[1])
      return json(
        knownTags.filter(
          (tag) => tag.category === params.get('category') && !tags.includes(tag.id),
        ),
      )
    }
    const position = /^\/api\/images\/(img\d)\/position$/.exec(path)
    if (position !== null) {
      const list = matching(tags)
      const index = list.findIndex((image) => image.id === position[1])
      const result: GalleryPosition = {
        id: position[1],
        inFilter: index >= 0,
        position: index >= 0 ? index + 1 : null,
        total: list.length,
        previousId: index > 0 ? list[index - 1].id : null,
        nextId: index >= 0 && index < list.length - 1 ? list[index + 1].id : null,
      }
      return json(result)
    }
    const tagsPut = /^\/api\/images\/(img\d)\/tags$/.exec(path)
    if (method === 'PUT' && tagsPut !== null) {
      const ids = (body as { tagIds: string[] }).tagIds
      tagsOf[tagsPut[1]] = knownTags
        .filter((tag) => ids.includes(tag.id))
        .map((tag) => imageTag(tag))
      return json(detail(tagsPut[1], tagsOf[tagsPut[1]]))
    }
    const one = /^\/api\/images\/(img\d)$/.exec(path)
    if (one !== null && method === 'GET') return json(detail(one[1], tagsOf[one[1]]))
    if (one !== null && method === 'DELETE') return noContent()
    if (method === 'DELETE' && url === '/api/tags/sara/star')
      return json({ id: 'sara', starCount: 13, starredToday: false })
    if (url.startsWith('/api/tags/search')) return json([beach])
    if (url === '/api/tags' && method === 'POST') {
      const request = body as { category: Tag['category']; name: string }
      return json(
        { id: `tag-${request.name}`, imageCount: 0, starCount: 0, ...request },
        201,
      )
    }
    return undefined
  })
}

describe('GalleryPage', () => {
  it('shows the filtered result with month groups and filters through still-matching facets', async () => {
    const calls: Call[] = []
    backend(calls)
    renderApp('/gallery?tag=sara')
    const user = userEvent.setup()

    expect(await screen.findByText('2 images', { selector: 'strong' })).toBeVisible()
    expect(screen.getByText('match all filters')).toBeVisible()
    expect(screen.getByRole('heading', { name: 'August 2025' })).toBeVisible()
    const people = screen.getByRole('combobox', { name: 'People' })
    const peopleField = people.closest('.bw-tag-input') as HTMLElement
    expect(within(peopleField).getByText('Sara')).toBeVisible()
    expect(within(peopleField).getByLabelText('14 stars')).toBeVisible()

    await user.click(screen.getByRole('combobox', { name: 'Places' }))
    await user.keyboard('{ArrowDown}')
    const listbox = await screen.findByRole('listbox', { name: 'Places suggestions' })
    expect(
      within(listbox).getByText('Only tags that still match · with Sara'),
    ).toBeVisible()
    await user.click(await within(listbox).findByRole('option', { name: /Asturias/ }))

    await waitFor(() => expect(window.location.search).toBe('?tag=sara&tag=asturias'))
    expect(
      calls.some(
        (call) =>
          call.url.startsWith('/api/images/gallery/facets') &&
          call.url.includes('tag=sara') &&
          call.url.includes('category=Places'),
      ),
    ).toBe(true)

    await user.click(screen.getByRole('button', { name: 'Clear filters' }))
    await waitFor(() => expect(window.location.search).toBe(''))
    expect(await screen.findByText('3 images', { selector: 'strong' })).toBeVisible()
    expect(screen.getByText('in your gallery')).toBeVisible()
  })

  it('moves focus with the arrows, opens the viewer, and navigates within the filter', async () => {
    const calls: Call[] = []
    backend(calls)
    renderApp('/gallery')
    const user = userEvent.setup()

    const thumbs = await screen.findAllByRole('button', { name: /^Image from/ })
    expect(thumbs).toHaveLength(3)
    thumbs[0].focus()
    await user.keyboard('{ArrowRight}')
    expect(thumbs[1]).toHaveFocus()
    await user.keyboard('{Enter}')

    const viewer = await screen.findByRole('dialog', { name: 'Image viewer' })
    expect(window.location.search).toBe('?image=img2')
    expect(await within(viewer).findByLabelText('2 / 3')).toBeVisible()
    expect(within(viewer).getByText('All images')).toBeVisible()
    expect(
      within(viewer).getByRole('link', { name: /Download original/ }),
    ).toHaveAttribute('href', '/api/images/img2/original')

    await user.keyboard('{ArrowRight}')
    await waitFor(() => expect(window.location.search).toBe('?image=img3'))
    expect(await within(viewer).findByLabelText('3 / 3')).toBeVisible()
    expect(within(viewer).getByRole('button', { name: /Next image/ })).toBeDisabled()

    await user.keyboard('{ArrowLeft}')
    await waitFor(() => expect(window.location.search).toBe('?image=img2'))

    await user.keyboard('{Escape}')
    await waitFor(() =>
      expect(screen.queryByRole('dialog', { name: 'Image viewer' })).toBeNull(),
    )
    expect(window.location.search).toBe('')
    await waitFor(() =>
      expect(screen.getAllByRole('button', { name: /^Image from/ })[1]).toHaveFocus(),
    )
  })

  it('filters from the viewer chips and toggles today’s star', async () => {
    const calls: Call[] = []
    backend(calls)
    renderApp('/gallery?image=img1')
    const user = userEvent.setup()

    const viewer = await screen.findByRole('dialog', { name: 'Image viewer' })
    const tags = await within(viewer).findByRole('region', { name: 'Image tags' })
    expect(
      within(tags).getByText(/Captured 14 Aug 2025, 19:42 · img1.jpg · 4 MB/),
    ).toBeVisible()

    const star = within(tags).getByRole('button', {
      name: 'Starred today, 14 stars. Undo',
    })
    expect(star).toHaveAttribute('aria-pressed', 'true')
    await user.click(star)
    expect(
      await within(tags).findByRole('button', {
        name: 'Give Sara a star today, 13 stars',
      }),
    ).toBeVisible()

    // Ctrl+click adds the tag to the filter and keeps the viewer open.
    await user.keyboard('{Control>}')
    await user.click(within(tags).getByRole('link', { name: 'Asturias' }))
    await user.keyboard('{/Control}')
    await waitFor(() => expect(window.location.search).toBe('?tag=asturias&image=img1'))
    expect(await within(viewer).findByText('Filtered by Asturias')).toBeVisible()

    // A plain click shows only that tag in the gallery.
    await user.click(within(tags).getByRole('link', { name: 'Lucía' }))
    await waitFor(() => expect(window.location.search).toBe('?tag=lucia'))
    expect(screen.queryByRole('dialog', { name: 'Image viewer' })).toBeNull()
    expect(
      calls.some(
        (call) => call.method === 'DELETE' && call.url === '/api/tags/sara/star',
      ),
    ).toBe(true)
  })

  it('stages tag edits until saved and keeps at least one tag', async () => {
    const calls: Call[] = []
    backend(calls)
    renderApp('/gallery?tag=asturias&image=img2')
    const user = userEvent.setup()

    const viewer = await screen.findByRole('dialog', { name: 'Image viewer' })
    await within(viewer).findByRole('region', { name: 'Image tags' })
    await user.keyboard('e')

    const editor = await within(viewer).findByRole('region', { name: 'Edit tags' })
    expect(within(editor).getByRole('combobox', { name: 'People' })).toHaveFocus()
    await user.click(within(editor).getByRole('button', { name: 'Remove Asturias' }))
    expect(
      within(editor).getByRole('button', { name: 'Restore Asturias' }),
    ).toBeVisible()
    expect(within(editor).getByText(/1 tag removed/)).toBeVisible()
    expect(calls.some((call) => call.method === 'PUT')).toBe(false)

    await user.keyboard('{Control>}{Enter}{/Control}')
    await waitFor(() =>
      expect(calls.find((call) => call.method === 'PUT')?.body).toEqual({
        tagIds: ['sara', 'beach'],
      }),
    )
    await waitFor(() =>
      expect(within(viewer).queryByRole('region', { name: 'Edit tags' })).toBeNull(),
    )
    // It no longer has Asturias: the viewer stays on it and says so.
    expect(
      await within(viewer).findByText('No longer matches this filter'),
    ).toBeVisible()

    // Removing every tag blocks saving.
    await user.keyboard('e')
    const again = await within(viewer).findByRole('region', { name: 'Edit tags' })
    await user.click(within(again).getByRole('button', { name: 'Remove Sara' }))
    await user.click(within(again).getByRole('button', { name: 'Remove Beach' }))
    expect(within(again).getByRole('button', { name: /Save tags/ })).toBeDisabled()
    await user.keyboard('{Control>}{Enter}{/Control}')
    expect(
      await within(again).findByText('Keep at least one tag before saving.'),
    ).toBeVisible()

    await user.keyboard('{Escape}')
    await waitFor(() =>
      expect(within(viewer).queryByRole('region', { name: 'Edit tags' })).toBeNull(),
    )
    expect(calls.filter((call) => call.method === 'PUT')).toHaveLength(1)
  })

  it('creates tags typed as new only when the edit is saved', async () => {
    const calls: Call[] = []
    backend(calls)
    renderApp('/gallery?image=img3')
    const user = userEvent.setup()

    const viewer = await screen.findByRole('dialog', { name: 'Image viewer' })
    await within(viewer).findByRole('region', { name: 'Image tags' })
    await user.keyboard('e')
    const editor = await within(viewer).findByRole('region', { name: 'Edit tags' })
    const people = within(editor).getByRole('combobox', { name: 'People' })

    await user.type(people, 'Nora')
    await user.click(
      await within(editor).findByRole('option', { name: /Create “Nora” in People/ }),
    )
    expect(within(editor).getByRole('button', { name: 'Remove Nora' })).toBeVisible()
    expect(people).toHaveFocus()
    expect(within(editor).getByText(/1 being added/)).toBeVisible()
    const posts = () =>
      calls.filter((call) => call.method === 'POST' && call.url === '/api/tags')
    expect(posts()).toHaveLength(0)

    await user.keyboard('{Control>}{Enter}{/Control}')
    await waitFor(() =>
      expect(calls.find((call) => call.method === 'PUT')?.body).toEqual({
        tagIds: ['lucia', 'tag-Nora'],
      }),
    )
    expect(posts().map((call) => call.body)).toEqual([
      { category: 'People', name: 'Nora' },
    ])
  })

  it('deletes the image after confirmation and shows the next one', async () => {
    const calls: Call[] = []
    backend(calls)
    renderApp('/gallery?image=img1')
    const user = userEvent.setup()

    const viewer = await screen.findByRole('dialog', { name: 'Image viewer' })
    await within(viewer).findByLabelText('1 / 3')
    await user.click(within(viewer).getByRole('button', { name: 'Delete' }))
    const confirm = await screen.findByRole('dialog', { name: 'Delete this image?' })
    await user.click(within(confirm).getByRole('button', { name: 'Delete image' }))

    await waitFor(() => expect(window.location.search).toBe('?image=img2'))
    expect(
      calls.some((call) => call.method === 'DELETE' && call.url === '/api/images/img1'),
    ).toBe(true)
    expect(await screen.findByText('Deleted “img1.jpg”.')).toBeVisible()
  })
})
