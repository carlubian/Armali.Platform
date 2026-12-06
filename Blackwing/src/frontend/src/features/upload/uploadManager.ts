import { isApiError } from '@/app/api/errors'

import {
  acceptedExtensions,
  acceptedTypes,
  maxBatchFiles,
  maxStatusIds,
  maxUploadBytes,
  type ImageStatusInfo,
  type UploadAccepted,
  type UploadRequest,
} from './api'

/**
 * - `waiting`: added, not sent yet.
 * - `uploading`: bytes on the wire.
 * - `uploadFailed`: the transfer failed (network, server); can be retried.
 * - `rejected`: refused for good (format, size); retrying would not help.
 * - `processing`: received; the server is generating derivatives.
 * - `queued`: processed and waiting in the queue.
 * - `processingFailed`: received but could not be processed.
 */
export type UploadState =
  | 'waiting'
  | 'uploading'
  | 'uploadFailed'
  | 'rejected'
  | 'processing'
  | 'queued'
  | 'processingFailed'

/** Why a file was refused or failed, as a translation key under `upload:errors`. */
export type UploadErrorKey =
  | 'tooLarge'
  | 'unsupported'
  | 'invalid'
  | 'connection'
  | 'server'

export interface UploadItem {
  key: string
  file: File
  name: string
  size: number
  state: UploadState
  loadedBytes: number
  imageId?: string
  errorKey?: UploadErrorKey
  /** Server-provided reason for `processingFailed`. */
  failureReason?: string
}

export interface UploadCounts {
  total: number
  waiting: number
  uploading: number
  /** Accepted by the server (processing, queued, or failed processing). */
  uploaded: number
  processing: number
  queued: number
  failed: number
}

export interface UploadSnapshot {
  items: readonly UploadItem[]
  counts: UploadCounts
  /** Bytes sent over bytes to send, for the items still being sent or sent in this batch. */
  progress: number
  /** Estimated seconds until every waiting file is sent; null until measurable. */
  etaSeconds: number | null
  /** Files are still to be sent: leaving the page would lose them. */
  isSending: boolean
  /** Anything still moving (sending or processing). */
  isActive: boolean
}

export interface AddResult {
  added: number
  /** Files over the batch limit that were not added. */
  overflow: number
}

export interface UploadTransport {
  upload: (request: UploadRequest) => Promise<UploadAccepted>
  fetchStatuses: (ids: readonly string[]) => Promise<ImageStatusInfo[]>
}

export interface UploadManagerOptions {
  concurrency?: number
  pollIntervalMs?: number
  now?: () => number
}

const sendingStates: ReadonlySet<UploadState> = new Set(['waiting', 'uploading'])

function isAcceptedFile(file: File): boolean {
  if ((acceptedTypes as readonly string[]).includes(file.type)) return true
  const name = file.name.toLowerCase()
  return (
    file.type === '' && acceptedExtensions.some((extension) => name.endsWith(extension))
  )
}

function errorKeyFor(error: unknown): { key: UploadErrorKey; retryable: boolean } {
  if (isApiError(error)) {
    if (error.status === 413) return { key: 'tooLarge', retryable: false }
    if (error.status === 415) return { key: 'unsupported', retryable: false }
    if (error.problem?.code === 'request.antiforgery')
      return { key: 'server', retryable: true }
    if (error.status === 400) return { key: 'invalid', retryable: false }
    if (error.kind === 'unavailable') return { key: 'connection', retryable: true }
  }
  return { key: 'server', retryable: true }
}

/**
 * Owns the upload batch for the whole signed-in session: a framework-free store
 * read through `useSyncExternalStore`, so progress survives navigation and also
 * feeds the top-bar indicator. Files are sent `concurrency` at a time; accepted
 * files are then polled until the server finishes processing them.
 */
export class UploadManager {
  private items: UploadItem[] = []
  private snapshot: UploadSnapshot
  private readonly listeners = new Set<() => void>()
  private readonly controllers = new Map<string, AbortController>()
  private readonly concurrency: number
  private readonly pollIntervalMs: number
  private readonly now: () => number
  private nextKey = 0
  private batchStartedAt: number | null = null
  private batchSentBytes = 0
  private pollTimer: ReturnType<typeof setTimeout> | null = null
  private polling = false

  constructor(
    private readonly transport: UploadTransport,
    options: UploadManagerOptions = {},
  ) {
    this.concurrency = options.concurrency ?? 3
    this.pollIntervalMs = options.pollIntervalMs ?? 2_000
    this.now = options.now ?? (() => Date.now())
    this.snapshot = this.buildSnapshot()
  }

  subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener)
    return () => this.listeners.delete(listener)
  }

  getSnapshot = (): UploadSnapshot => this.snapshot

  /** Adds files to the batch; ones over the size or format rules are marked rejected. */
  add(files: readonly File[]): AddResult {
    const room = Math.max(0, maxBatchFiles - this.countSending())
    const taken = files.slice(0, room)
    if (taken.length === 0) return { added: 0, overflow: files.length }

    if (!this.isSendingNow()) {
      this.batchStartedAt = null
      this.batchSentBytes = 0
    }

    const added = taken.map<UploadItem>((file) => {
      const base = {
        key: `upload-${++this.nextKey}`,
        file,
        name: file.name,
        size: file.size,
        loadedBytes: 0,
      }
      if (file.size > maxUploadBytes)
        return { ...base, state: 'rejected', errorKey: 'tooLarge' }
      if (!isAcceptedFile(file))
        return { ...base, state: 'rejected', errorKey: 'unsupported' }
      return { ...base, state: 'waiting' }
    })
    this.items = [...this.items, ...added]
    this.pump()
    this.emit()
    return { added: taken.length, overflow: files.length - taken.length }
  }

  retry(key: string): void {
    this.update(key, (item) =>
      item.state === 'uploadFailed'
        ? { ...item, state: 'waiting', loadedBytes: 0, errorKey: undefined }
        : item,
    )
    this.pump()
    this.emit()
  }

  retryAllFailed(): void {
    this.items = this.items.map((item) =>
      item.state === 'uploadFailed'
        ? { ...item, state: 'waiting', loadedBytes: 0, errorKey: undefined }
        : item,
    )
    this.pump()
    this.emit()
  }

  /** Removes every item that needs nothing more (done, refused, or failed). */
  clearFinished(): void {
    this.items = this.items.filter(
      (item) => sendingStates.has(item.state) || item.state === 'processing',
    )
    this.emit()
  }

  /** Cancels transfers and polling (sign-out or unmount). */
  dispose(): void {
    for (const controller of this.controllers.values()) controller.abort()
    this.controllers.clear()
    if (this.pollTimer !== null) clearTimeout(this.pollTimer)
    this.pollTimer = null
  }

  private pump(): void {
    while (this.controllers.size < this.concurrency) {
      const next = this.items.find((item) => item.state === 'waiting')
      if (next === undefined) break
      this.start(next)
    }
  }

  private start(item: UploadItem): void {
    const controller = new AbortController()
    this.controllers.set(item.key, controller)
    this.batchStartedAt ??= this.now()
    this.update(item.key, (current) => ({
      ...current,
      state: 'uploading',
      loadedBytes: 0,
    }))

    this.transport
      .upload({
        file: item.file,
        signal: controller.signal,
        onProgress: (loaded) => {
          this.update(item.key, (current) => ({
            ...current,
            loadedBytes: Math.min(loaded, current.size),
          }))
          this.emit()
        },
      })
      .then((accepted) => {
        this.batchSentBytes += item.size
        this.update(item.key, (current) => ({
          ...current,
          state: 'processing',
          loadedBytes: current.size,
          imageId: accepted.id,
        }))
        this.schedulePoll()
      })
      .catch((error: unknown) => {
        if (controller.signal.aborted) return
        const { key, retryable } = errorKeyFor(error)
        this.update(item.key, (current) => ({
          ...current,
          state: retryable ? 'uploadFailed' : 'rejected',
          loadedBytes: 0,
          errorKey: key,
        }))
      })
      .finally(() => {
        if (this.controllers.get(item.key) !== controller) return
        this.controllers.delete(item.key)
        this.pump()
        this.emit()
      })
  }

  private schedulePoll(): void {
    if (this.pollTimer !== null || this.polling) return
    this.pollTimer = setTimeout(() => {
      this.pollTimer = null
      void this.poll()
    }, this.pollIntervalMs)
  }

  private async poll(): Promise<void> {
    const ids = this.items
      .filter((item) => item.state === 'processing' && item.imageId !== undefined)
      .map((item) => item.imageId as string)
    if (ids.length === 0) return

    this.polling = true
    try {
      for (let start = 0; start < ids.length; start += maxStatusIds) {
        const statuses = await this.transport.fetchStatuses(
          ids.slice(start, start + maxStatusIds),
        )
        this.applyStatuses(statuses)
      }
    } catch {
      // Keep the items as they are and try again at the next interval.
    } finally {
      this.polling = false
    }

    this.emit()
    if (this.items.some((item) => item.state === 'processing')) this.schedulePoll()
  }

  private applyStatuses(statuses: readonly ImageStatusInfo[]): void {
    const byId = new Map(statuses.map((status) => [status.id, status]))
    this.items = this.items.map((item) => {
      const status = item.imageId === undefined ? undefined : byId.get(item.imageId)
      if (item.state !== 'processing' || status === undefined) return item
      if (status.status === 'Failed') {
        return {
          ...item,
          state: 'processingFailed',
          failureReason: status.failureReason ?? undefined,
        }
      }
      if (status.status === 'Processing') return item
      // Pending, or already handled elsewhere (validated or rejected in the queue).
      return { ...item, state: 'queued' }
    })
  }

  private update(key: string, change: (item: UploadItem) => UploadItem): void {
    this.items = this.items.map((item) => (item.key === key ? change(item) : item))
  }

  private countSending(): number {
    return this.items.filter((item) => sendingStates.has(item.state)).length
  }

  private isSendingNow(): boolean {
    return this.items.some((item) => sendingStates.has(item.state))
  }

  private emit(): void {
    this.snapshot = this.buildSnapshot()
    for (const listener of this.listeners) listener()
  }

  private buildSnapshot(): UploadSnapshot {
    const counts: UploadCounts = {
      total: this.items.length,
      waiting: 0,
      uploading: 0,
      uploaded: 0,
      processing: 0,
      queued: 0,
      failed: 0,
    }
    let pendingBytes = 0
    let inFlightBytes = 0
    for (const item of this.items) {
      switch (item.state) {
        case 'waiting':
          counts.waiting++
          pendingBytes += item.size
          break
        case 'uploading':
          counts.uploading++
          pendingBytes += item.size - item.loadedBytes
          inFlightBytes += item.loadedBytes
          break
        case 'processing':
          counts.uploaded++
          counts.processing++
          break
        case 'queued':
          counts.uploaded++
          counts.queued++
          break
        case 'processingFailed':
          counts.uploaded++
          counts.failed++
          break
        case 'uploadFailed':
        case 'rejected':
          counts.failed++
          break
      }
    }

    const sentBytes = this.batchSentBytes + inFlightBytes
    const totalBytes = sentBytes + pendingBytes
    const isSending = counts.waiting + counts.uploading > 0
    let etaSeconds: number | null = null
    if (isSending && this.batchStartedAt !== null && sentBytes > 0) {
      const elapsedSeconds = (this.now() - this.batchStartedAt) / 1000
      if (elapsedSeconds >= 1)
        etaSeconds = Math.ceil(pendingBytes / (sentBytes / elapsedSeconds))
    }

    return {
      items: this.items,
      counts,
      progress: totalBytes === 0 ? (isSending ? 0 : 1) : sentBytes / totalBytes,
      etaSeconds,
      isSending,
      isActive: isSending || counts.processing > 0,
    }
  }
}
