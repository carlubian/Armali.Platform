import { useCallback, useEffect, useRef, useState } from 'react'

import { fetchImageStatuses } from '@/features/upload/api'

import { fetchImage, fetchQueuePage, type QueueImage } from './api'

export interface QueueItemsState {
  status: 'loading' | 'ready' | 'error'
  /** Loaded images in arrival order, decided ones included (the page marks them). */
  items: QueueImage[]
  nextCursor: number | null
  /** Images still to decide on the server (processing or pending). */
  remaining: number
  failed: number
}

const processingPollMs = 2_000
const arrivalsPollMs = 5_000
/** Load the next page when the current image is this close to the end. */
const prefetchDistance = 10

const initial: QueueItemsState = {
  status: 'loading',
  items: [],
  nextCursor: null,
  remaining: 0,
  failed: 0,
}

async function fetchFirstPage(): Promise<QueueItemsState> {
  try {
    const page = await fetchQueuePage(null)
    return {
      status: 'ready',
      items: page.items,
      nextCursor: page.nextCursor,
      remaining: page.remaining,
      failed: page.failed,
    }
  } catch {
    return { ...initial, status: 'error' }
  }
}

function append(items: QueueImage[], page: QueueImage[]): QueueImage[] {
  const known = new Set(items.map((item) => item.id))
  return [...items, ...page.filter((item) => !known.has(item.id))]
}

/**
 * The queue as the page sees it: a growing list in arrival order. Further pages
 * load as the user approaches the end; at the end, new arrivals are polled for;
 * images still processing are polled until they become workable (or fail).
 */
export function useQueueItems(currentIndex: number) {
  const [state, setState] = useState<QueueItemsState>(initial)
  const stateRef = useRef(state)
  useEffect(() => {
    stateRef.current = state
  }, [state])
  const loadingMore = useRef(false)

  const load = useCallback(async () => {
    setState(initial)
    setState(await fetchFirstPage())
  }, [])

  /** Next page (or, at the end, anything that arrived since the last item). */
  const loadMore = useCallback(async () => {
    const current = stateRef.current
    if (loadingMore.current || current.status !== 'ready') return
    const last = current.items.at(-1)
    const after = current.nextCursor ?? last?.queueSeq ?? null
    loadingMore.current = true
    try {
      const page = await fetchQueuePage(after)
      setState((previous) => ({
        ...previous,
        items: append(previous.items, page.items),
        nextCursor: page.nextCursor,
        remaining: page.remaining,
        failed: page.failed,
      }))
    } catch {
      // Transient: the next poll or navigation tries again.
    } finally {
      loadingMore.current = false
    }
  }, [])

  useEffect(() => {
    let active = true
    void fetchFirstPage().then((first) => {
      if (active) setState(first)
    })
    return () => {
      active = false
    }
  }, [])

  // Prefetch when nearing the end of what is loaded.
  const { status, items, nextCursor } = state
  useEffect(() => {
    if (
      status === 'ready' &&
      nextCursor !== null &&
      currentIndex >= items.length - prefetchDistance
    ) {
      void loadMore()
    }
  }, [status, nextCursor, currentIndex, items.length, loadMore])

  // At the end of the queue: pick up images that finish uploading meanwhile.
  useEffect(() => {
    if (status !== 'ready' || nextCursor !== null) return
    const timer = setInterval(() => void loadMore(), arrivalsPollMs)
    return () => clearInterval(timer)
  }, [status, nextCursor, loadMore])

  // Placeholders: poll until each one is pending (then load its detail) or failed.
  const processingIds = items
    .filter((item) => item.status === 'Processing')
    .map((item) => item.id)
    .slice(0, 200)
  const processingKey = processingIds.join(',')
  useEffect(() => {
    if (processingKey === '') return
    const ids = processingKey.split(',')
    const timer = setInterval(() => {
      void (async () => {
        try {
          const statuses = await fetchImageStatuses(ids)
          const byId = new Map(statuses.map((entry) => [entry.id, entry.status]))
          const ready = ids.filter((id) => byId.get(id) === 'Pending')
          const gone = ids.filter((id) => {
            const value = byId.get(id)
            return value !== 'Pending' && value !== 'Processing'
          })
          const details = await Promise.all(
            ready.map((id) => fetchImage(id).catch(() => null)),
          )
          const replaced = new Map(
            details.filter((item) => item !== null).map((item) => [item.id, item]),
          )
          if (replaced.size === 0 && gone.length === 0) return
          setState((current) => ({
            ...current,
            failed: current.failed + gone.length,
            remaining: Math.max(0, current.remaining - gone.length),
            items: current.items
              .filter((item) => !gone.includes(item.id))
              .map((item) => replaced.get(item.id) ?? item),
          }))
        } catch {
          // Try again at the next tick.
        }
      })()
    }, processingPollMs)
    return () => clearInterval(timer)
  }, [processingKey])

  const removeItem = useCallback((id: string) => {
    setState((current) => ({
      ...current,
      items: current.items.filter((item) => item.id !== id),
    }))
  }, [])

  const adjustRemaining = useCallback((delta: number) => {
    setState((current) => ({
      ...current,
      remaining: Math.max(0, current.remaining + delta),
    }))
  }, [])

  const setFailed = useCallback((failed: number) => {
    setState((current) => ({ ...current, failed }))
  }, [])

  return { ...state, reload: load, removeItem, adjustRemaining, setFailed }
}
