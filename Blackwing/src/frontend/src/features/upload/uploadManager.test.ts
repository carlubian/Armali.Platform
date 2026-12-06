import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { ApiError } from '@/app/api/errors'

import type { ImageStatusInfo, UploadAccepted, UploadRequest } from './api'
import { UploadManager, type UploadTransport } from './uploadManager'

interface PendingUpload {
  request: UploadRequest
  resolve: (value: UploadAccepted) => void
  reject: (error: unknown) => void
}

function image(name: string, size = 1_000, type = 'image/jpeg'): File {
  return new File([new Uint8Array(size)], name, { type })
}

function fakeTransport() {
  const pending: PendingUpload[] = []
  const statuses = new Map<string, ImageStatusInfo>()
  const transport: UploadTransport = {
    upload: (request) =>
      new Promise<UploadAccepted>((resolve, reject) => {
        pending.push({ request, resolve, reject })
      }),
    fetchStatuses: vi.fn((ids: readonly string[]) =>
      Promise.resolve(ids.flatMap((id) => statuses.get(id) ?? [])),
    ),
  }
  return { transport, pending, statuses }
}

function accept(upload: PendingUpload, id: string) {
  upload.resolve({
    id,
    status: 'Processing',
    fileName: upload.request.file.name,
    sizeBytes: 1,
  })
}

async function settle() {
  await vi.advanceTimersByTimeAsync(0)
}

beforeEach(() => vi.useFakeTimers())
afterEach(() => vi.useRealTimers())

describe('UploadManager', () => {
  it('sends three files at a time and starts the next as one finishes', async () => {
    const { transport, pending } = fakeTransport()
    const manager = new UploadManager(transport)

    manager.add([image('a.jpg'), image('b.jpg'), image('c.jpg'), image('d.jpg')])

    expect(pending.map((upload) => upload.request.file.name)).toEqual([
      'a.jpg',
      'b.jpg',
      'c.jpg',
    ])
    expect(manager.getSnapshot().counts).toMatchObject({ uploading: 3, waiting: 1 })
    expect(manager.getSnapshot().isSending).toBe(true)

    accept(pending[0], 'id-a')
    await settle()

    expect(pending).toHaveLength(4)
    expect(manager.getSnapshot().counts).toMatchObject({
      uploading: 3,
      waiting: 0,
      processing: 1,
    })
  })

  it('reports progress and refuses unsupported or oversized files without sending them', () => {
    const { transport, pending } = fakeTransport()
    const manager = new UploadManager(transport)

    manager.add([
      image('photo.jpg', 1_000),
      image('scan.heic', 1_000, 'image/heic'),
      image('huge.png', 51 * 1024 * 1024, 'image/png'),
    ])
    pending[0].request.onProgress(250)

    const { items, counts, progress } = manager.getSnapshot()
    expect(pending).toHaveLength(1)
    expect(items.map((item) => [item.name, item.state, item.errorKey])).toEqual([
      ['photo.jpg', 'uploading', undefined],
      ['scan.heic', 'rejected', 'unsupported'],
      ['huge.png', 'rejected', 'tooLarge'],
    ])
    expect(counts.failed).toBe(2)
    expect(progress).toBeCloseTo(0.25)
  })

  it('keeps network failures retryable and server refusals final', async () => {
    const { transport, pending } = fakeTransport()
    const manager = new UploadManager(transport)
    manager.add([image('a.jpg'), image('b.jpg')])

    pending[0].reject(new ApiError('unavailable', null))
    pending[1].reject(
      new ApiError('unexpected', 415, { code: 'image.unsupported_format' }),
    )
    await settle()

    expect(
      manager.getSnapshot().items.map((item) => [item.state, item.errorKey]),
    ).toEqual([
      ['uploadFailed', 'connection'],
      ['rejected', 'unsupported'],
    ])

    manager.retry(manager.getSnapshot().items[0].key)

    expect(pending).toHaveLength(3)
    expect(manager.getSnapshot().items[0].state).toBe('uploading')
  })

  it('polls accepted files until the server has processed them', async () => {
    const { transport, pending, statuses } = fakeTransport()
    const manager = new UploadManager(transport, { pollIntervalMs: 1_000 })
    manager.add([image('a.jpg'), image('b.jpg')])
    accept(pending[0], 'id-a')
    accept(pending[1], 'id-b')
    await settle()
    statuses.set('id-a', {
      id: 'id-a',
      status: 'Processing',
      failureReason: null,
      width: null,
      height: null,
    })
    statuses.set('id-b', {
      id: 'id-b',
      status: 'Failed',
      failureReason: 'Damaged file.',
      width: null,
      height: null,
    })

    await vi.advanceTimersByTimeAsync(1_000)

    expect(manager.getSnapshot().items.map((item) => item.state)).toEqual([
      'processing',
      'processingFailed',
    ])
    expect(manager.getSnapshot().items[1].failureReason).toBe('Damaged file.')

    statuses.set('id-a', {
      id: 'id-a',
      status: 'Pending',
      failureReason: null,
      width: 10,
      height: 10,
    })
    await vi.advanceTimersByTimeAsync(1_000)

    expect(manager.getSnapshot().items[0].state).toBe('queued')
    expect(manager.getSnapshot().isActive).toBe(false)
    await vi.advanceTimersByTimeAsync(5_000)
    expect(transport.fetchStatuses).toHaveBeenCalledTimes(2)
  })

  it('limits a batch to 200 files still to send', () => {
    const { transport } = fakeTransport()
    const manager = new UploadManager(transport)

    const first = manager.add(
      Array.from({ length: 150 }, (_, index) => image(`${index}.jpg`)),
    )
    const second = manager.add(
      Array.from({ length: 80 }, (_, index) => image(`x${index}.jpg`)),
    )

    expect(first).toEqual({ added: 150, overflow: 0 })
    expect(second).toEqual({ added: 50, overflow: 30 })
    expect(manager.getSnapshot().counts.total).toBe(200)
  })

  it('estimates the time left from the measured throughput', async () => {
    let now = 0
    const { transport, pending } = fakeTransport()
    const manager = new UploadManager(transport, { concurrency: 1, now: () => now })
    manager.add([image('a.jpg', 1_000), image('b.jpg', 1_000), image('c.jpg', 1_000)])

    now = 2_000
    accept(pending[0], 'id-a')
    await settle()

    // 1,000 bytes in 2 s; 2,000 bytes to go.
    expect(manager.getSnapshot().etaSeconds).toBe(4)
  })

  it('clears finished rows and stops transfers on dispose', () => {
    const { transport, pending } = fakeTransport()
    const manager = new UploadManager(transport)
    manager.add([image('a.jpg'), image('bad.gif', 10, 'image/gif')])

    manager.clearFinished()
    expect(manager.getSnapshot().items.map((item) => item.name)).toEqual(['a.jpg'])

    manager.dispose()
    expect(pending[0].request.signal.aborted).toBe(true)
  })
})
