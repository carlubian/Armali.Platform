import { useEffect, useImperativeHandle, useMemo, useRef, useState } from 'react'
import type { KeyboardEvent, Ref } from 'react'
import { useTranslation } from 'react-i18next'

import { fallbackLanguage } from '@/app/i18n/i18n'
import { formatDate, formatNumber } from '@/app/i18n/formatters'
import { Button, Spinner } from '@/components/ui'
import { thumbnailUrl } from '@/features/upload/api'

import { monthKey, type GalleryImage, type GalleryMonth } from './api'

export interface ThumbnailGridHandle {
  /** Moves the keyboard focus to an image, if it is loaded, and scrolls to it. */
  focusImage: (id: string) => void
}

interface ThumbnailGridProps {
  ref?: Ref<ThumbnailGridHandle>
  items: readonly GalleryImage[]
  /** Totals per month for the whole result, so headers are right before every page loads. */
  months: readonly GalleryMonth[] | undefined
  hasNextPage: boolean
  isFetchingNextPage: boolean
  nextPageFailed: boolean
  onLoadMore: () => void
  onOpen: (id: string) => void
}

interface MonthGroup {
  key: string
  label: string
  items: GalleryImage[]
}

/** How far below the viewport the next page starts loading. */
const loadAheadMargin = '1200px 0px'

function monthLabel(key: string): string {
  const [year, month] = key.split('-').map(Number)
  return new Intl.DateTimeFormat(fallbackLanguage, {
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  }).format(new Date(Date.UTC(year, month - 1, 15)))
}

/**
 * The gallery grid: loaded images grouped by month (headers carry the month
 * total of the whole result), a roving focus moved with the arrow keys (↑/↓ go
 * to the nearest image in the row above or below, across month groups), Enter
 * to open, and a sentinel that loads the next page ahead of the scroll. Month
 * sections use `content-visibility: auto`, so off-screen groups cost little
 * layout even with thousands of thumbnails loaded.
 */
export function ThumbnailGrid({
  ref,
  items,
  months,
  hasNextPage,
  isFetchingNextPage,
  nextPageFailed,
  onLoadMore,
  onOpen,
}: ThumbnailGridProps) {
  const { t } = useTranslation('gallery')
  const containerRef = useRef<HTMLDivElement>(null)
  const sentinelRef = useRef<HTMLDivElement>(null)
  const [focusedId, setFocusedId] = useState<string | null>(null)

  const groups = useMemo(() => {
    const result: MonthGroup[] = []
    for (const item of items) {
      const last = result.at(-1)
      if (last?.key === item.month) last.items.push(item)
      else
        result.push({ key: item.month, label: monthLabel(item.month), items: [item] })
    }
    return result
  }, [items])

  const monthTotals = useMemo(() => {
    const totals = new Map<string, number>()
    for (const month of months ?? [])
      totals.set(monthKey(month.year, month.month), month.count)
    return totals
  }, [months])

  // The focused image must exist; otherwise the first one takes the tab stop.
  const activeId =
    focusedId !== null && items.some((item) => item.id === focusedId)
      ? focusedId
      : (items[0]?.id ?? null)

  const thumbs = () =>
    Array.from(
      containerRef.current?.querySelectorAll<HTMLElement>('[data-image-id]') ?? [],
    )

  const focusElement = (element: HTMLElement | undefined) => {
    if (element === undefined) return
    setFocusedId(element.dataset.imageId ?? null)
    element.focus({ preventScroll: true })
    // Optional call: jsdom has no scrollIntoView.
    element.scrollIntoView?.({ block: 'nearest' })
  }

  useImperativeHandle(ref, () => ({
    focusImage: (id) =>
      focusElement(thumbs().find((element) => element.dataset.imageId === id)),
  }))

  // Load the next page when the end of the grid comes near.
  const canLoad = hasNextPage && !isFetchingNextPage && !nextPageFailed
  const onLoadMoreRef = useRef(onLoadMore)
  useEffect(() => {
    onLoadMoreRef.current = onLoadMore
  })
  useEffect(() => {
    const sentinel = sentinelRef.current
    if (!canLoad || sentinel === null || typeof IntersectionObserver === 'undefined')
      return
    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) onLoadMoreRef.current()
      },
      { rootMargin: loadAheadMargin },
    )
    observer.observe(sentinel)
    return () => observer.disconnect()
  }, [canLoad, items.length])

  function onKeyDown(event: KeyboardEvent<HTMLButtonElement>) {
    if (event.ctrlKey || event.altKey || event.metaKey) return
    const all = thumbs()
    const current = all.findIndex((element) => element === document.activeElement)
    if (current < 0) return

    let target: HTMLElement | undefined
    switch (event.key) {
      case 'ArrowRight':
        target = all[current + 1]
        break
      case 'ArrowLeft':
        target = all[current - 1]
        break
      case 'ArrowDown':
      case 'ArrowUp':
        target = verticalNeighbour(all, current, event.key === 'ArrowDown' ? 1 : -1)
        break
      case 'Home':
        target = all[0]
        break
      case 'End':
        target = all.at(-1)
        break
      default:
        return
    }
    event.preventDefault()
    focusElement(target)
  }

  return (
    <div
      ref={containerRef}
      className="bw-gallery__groups"
      role="group"
      aria-label={t('gridLabel')}
    >
      {groups.map((group) => {
        const count = monthTotals.get(group.key) ?? group.items.length
        return (
          <section
            key={group.key}
            className="bw-gallery__month"
            aria-labelledby={`bw-month-${group.key}`}
            style={{ containIntrinsicSize: `auto ${Math.ceil(count / 6) * 200}px` }}
          >
            <div className="bw-gallery__month-head">
              <h2 id={`bw-month-${group.key}`} className="armali-eyebrow">
                {group.label}
              </h2>
              <span>{t('monthCount', { count, formatted: formatNumber(count) })}</span>
            </div>
            <div className="bw-gallery__grid">
              {group.items.map((item) => (
                <button
                  key={item.id}
                  type="button"
                  className="bw-thumb"
                  data-image-id={item.id}
                  tabIndex={item.id === activeId ? 0 : -1}
                  aria-label={t('imageLabel', { date: formatDate(item.effectiveAt) })}
                  onFocus={() => setFocusedId(item.id)}
                  onKeyDown={onKeyDown}
                  onClick={() => onOpen(item.id)}
                >
                  <img
                    src={thumbnailUrl(item.id)}
                    alt=""
                    loading="lazy"
                    decoding="async"
                  />
                </button>
              ))}
            </div>
          </section>
        )
      })}
      <div ref={sentinelRef} className="bw-gallery__sentinel">
        {isFetchingNextPage && <Spinner size={24} label={t('loadingMore')} />}
        {nextPageFailed && (
          <div className="bw-gallery__state" role="alert">
            <p>{t('loadMoreFailed')}</p>
            <Button variant="outline" size="sm" onClick={onLoadMore}>
              {t('common.tryAgain', { ns: 'platform' })}
            </Button>
          </div>
        )}
      </div>
    </div>
  )
}

/**
 * The image in the next row above or below (by layout, so it works across month
 * groups) whose centre is closest horizontally to the current one.
 */
function verticalNeighbour(
  all: HTMLElement[],
  current: number,
  direction: 1 | -1,
): HTMLElement | undefined {
  const from = all[current].getBoundingClientRect()
  const centre = from.left + from.width / 2
  let rowTop: number | null = null
  let best: HTMLElement | undefined
  let bestDistance = Number.POSITIVE_INFINITY
  for (
    let index = current + direction;
    index >= 0 && index < all.length;
    index += direction
  ) {
    const rect = all[index].getBoundingClientRect()
    const beyond =
      direction === 1 ? rect.top >= from.bottom - 1 : rect.bottom <= from.top + 1
    if (!beyond) continue
    if (rowTop === null) rowTop = rect.top
    else if (Math.abs(rect.top - rowTop) > 1) break
    const distance = Math.abs(rect.left + rect.width / 2 - centre)
    if (distance < bestDistance) {
      bestDistance = distance
      best = all[index]
    }
  }
  // Without layout (no row found), fall back to the next or previous image.
  return best ?? all[current + direction]
}
