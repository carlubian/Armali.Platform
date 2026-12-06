import { fireEvent, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { json, mockFetch, userSession } from '@/test/mockBackend'
import { renderApp } from '@/test/renderApp'

import type { UploadAccepted, UploadRequest } from './api'

const uploads: { request: UploadRequest; resolve: (value: UploadAccepted) => void }[] =
  []

vi.mock('./api', async (importOriginal) => {
  const original = await importOriginal<typeof import('./api')>()
  return {
    ...original,
    uploadImage: (request: UploadRequest) =>
      new Promise<UploadAccepted>((resolve) => uploads.push({ request, resolve })),
  }
})

afterEach(() => {
  uploads.length = 0
  vi.restoreAllMocks()
})

function backend(statuses: Record<string, string> = {}) {
  return mockFetch(({ url }) => {
    if (url === '/api/session') return json(userSession)
    if (url === '/api/images/summary')
      return json({ processing: 0, pending: 45, failed: 0 })
    if (url.startsWith('/api/images/status')) {
      const ids = new URLSearchParams(url.split('?')[1]).getAll('id')
      return json(
        ids.map((id) => ({
          id,
          status: statuses[id] ?? 'Processing',
          failureReason: null,
          width: null,
          height: null,
        })),
      )
    }
    return undefined
  })
}

function file(name: string, type = 'image/jpeg') {
  return new File([new Uint8Array(2048)], name, { type })
}

describe('UploadPage', () => {
  it('uploads chosen files and shows each one in the batch', async () => {
    backend()
    renderApp('/upload')

    expect(await screen.findByRole('heading', { name: 'Upload images' })).toBeVisible()
    expect(await screen.findByText('45')).toBeVisible()

    const input = screen.getByTestId('upload-input')
    await userEvent.upload(input, [file('IMG_1.jpg'), file('notes.gif', 'image/gif')], {
      applyAccept: false,
    })

    const rows = within(screen.getByRole('list', { name: 'Current batch' }))
    expect(
      await rows.findByText('Not uploaded — not a JPG, PNG or WebP image'),
    ).toBeVisible()
    expect(rows.getByText('Uploading · 0%')).toBeVisible()
    expect(screen.getByRole('heading', { name: 'Uploading 1 of 2' })).toBeVisible()
    // The global indicator links back to this page from any screen.
    expect(
      screen.getByRole('link', { name: /Uploading 1 of 2\. Open uploads/ }),
    ).toHaveAttribute('href', '/upload')

    uploads[0].resolve({
      id: 'img-1',
      status: 'Processing',
      fileName: 'IMG_1.jpg',
      sizeBytes: 2048,
    })

    expect(await rows.findByText('Processing…')).toBeVisible()
    expect(
      screen.getByRole('heading', { name: 'Processing 1 on the server' }),
    ).toBeVisible()
  })

  it('accepts files dropped on the dropzone', async () => {
    backend()
    renderApp('/upload')
    const zone = await screen.findByRole('region', {
      name: /Drop up to 200 images here/,
    })

    fireEvent.drop(zone, {
      dataTransfer: { files: [file('dropped.png', 'image/png')] },
    })

    expect(await screen.findByText('dropped.png')).toBeVisible()
    expect(uploads).toHaveLength(1)
  })
})
