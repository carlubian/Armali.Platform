import {
  keepPreviousData,
  useInfiniteQuery,
  useQuery,
  type InfiniteData,
} from '@tanstack/react-query'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import type { Ref } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useLocation, useNavigate, useSearchParams } from 'react-router-dom'

import { formatNumber } from '@/app/i18n/formatters'
import { PageHeader } from '@/components/page/PageHeader'
import { Button, Spinner, Tabs } from '@/components/ui'
import { tagCategories, type Tag, type TagCategory } from '@/features/tags/api'
import { TagChipInput } from '@/features/tags/TagChipInput'

import {
  fetchGalleryFacets,
  fetchGalleryPage,
  fetchGallerySummary,
  galleryFacetsKey,
  galleryPagesKey,
  gallerySearch,
  gallerySummaryKey,
  readGalleryState,
  type GalleryPage as GalleryPageData,
  type GalleryState,
} from './api'
import { ThumbnailGrid, type ThumbnailGridHandle } from './ThumbnailGrid'
import { Viewer } from './Viewer'

import '@/components/page/Page.css'
import './GalleryPage.css'

/** Keys that focus a filter input from anywhere on the page (REQUIREMENTS 9). */
const filterKeys: Record<string, TagCategory> = {
  KeyP: 'People',
  KeyL: 'Places',
  KeyT: 'Topics',
}

/** Router state marking a viewer opened from this gallery, so closing goes back. */
interface ViewerHistoryState {
  viewerFromGallery?: boolean
}

function isTyping(target: EventTarget | null): boolean {
  return (
    target instanceof HTMLElement &&
    (target.isContentEditable ||
      ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName))
  )
}

function Kbd({ children }: { children: string }) {
  return <kbd className="bw-kbd">{children}</kbd>
}

/**
 * `/gallery`: validated images filtered by tags (AND), grouped by month, with
 * infinite scroll and keyboard focus (REQUIREMENTS 6). The filter, the order,
 * and the open image live in the address; the viewer is drawn over the gallery
 * so closing it returns to the same scroll position.
 */
export function GalleryPage() {
  const { t } = useTranslation('gallery')
  const navigate = useNavigate()
  const location = useLocation()
  const [searchParams] = useSearchParams()
  const state = useMemo(() => readGalleryState(searchParams), [searchParams])
  const { tagIds, sort, imageId } = state
  const gridRef = useRef<ThumbnailGridHandle>(null)
  const inputRefs = useRef<Record<TagCategory, HTMLInputElement | null>>({
    People: null,
    Places: null,
    Topics: null,
  })
  // Tags seen in this page (summary, facets, viewer chips), so the filter chips
  // show at once when a tag is added, before the summary comes back.
  const [knownTags, setKnownTags] = useState<Record<string, Tag>>({})
  const remember = useCallback((tags: readonly Tag[]) => {
    setKnownTags((previous) => {
      const next = { ...previous }
      for (const tag of tags) next[tag.id] = tag
      return next
    })
  }, [])

  const go = useCallback(
    (next: GalleryState, options: { replace?: boolean; state?: unknown } = {}) =>
      void navigate(
        { pathname: '/gallery', search: gallerySearch(next) },
        { replace: options.replace ?? false, state: options.state },
      ),
    [navigate],
  )

  const summary = useQuery({
    queryKey: gallerySummaryKey(tagIds),
    queryFn: ({ signal }) => fetchGallerySummary(tagIds, signal),
    placeholderData: keepPreviousData,
  })
  const summaryTags = summary.isPlaceholderData ? undefined : summary.data?.tags

  // An address may name a tag that was deleted since: drop it quietly.
  useEffect(() => {
    if (summaryTags === undefined) return
    const existing = new Set(summaryTags.map((tag) => tag.id))
    if (tagIds.some((id) => !existing.has(id))) {
      go(
        { ...state, tagIds: tagIds.filter((id) => existing.has(id)) },
        { replace: true },
      )
    }
  }, [go, state, summaryTags, tagIds])

  const pages = useInfiniteQuery({
    queryKey: galleryPagesKey(tagIds, sort),
    queryFn: ({ pageParam, signal }) =>
      fetchGalleryPage(tagIds, sort, pageParam, signal),
    initialPageParam: null as string | null,
    getNextPageParam: (last: GalleryPageData) => last.nextCursor,
  })
  const items = useMemo(
    () => pages.data?.pages.flatMap((page) => page.items) ?? [],
    [pages.data],
  )

  const tagLookup = useMemo(() => {
    const lookup = { ...knownTags }
    for (const tag of summary.data?.tags ?? []) lookup[tag.id] = tag
    return lookup
  }, [knownTags, summary.data])
  const filterTags = tagIds
    .map((id) => tagLookup[id])
    .filter((tag): tag is Tag => tag !== undefined)

  const setFilter = useCallback(
    (nextIds: string[]) => go({ tagIds: nextIds, sort, imageId: null }),
    [go, sort],
  )
  const addFilter = (tag: Tag) => {
    remember([tag])
    if (!tagIds.includes(tag.id)) setFilter([...tagIds, tag.id])
  }
  const removeFilter = (tag: Tag) => setFilter(tagIds.filter((id) => id !== tag.id))

  const openImage = (id: string) =>
    go(
      { ...state, imageId: id },
      { state: { viewerFromGallery: true } satisfies ViewerHistoryState },
    )
  const closeViewer = useCallback(() => {
    const closing = imageId
    if ((location.state as ViewerHistoryState | null)?.viewerFromGallery === true) {
      void navigate(-1)
    } else {
      go({ ...state, imageId: null }, { replace: true })
    }
    if (closing !== null) setTimeout(() => gridRef.current?.focusImage(closing), 0)
  }, [go, imageId, location.state, navigate, state])

  // P / L / T jump to a filter (not while typing or while the viewer is open).
  const viewerOpen = imageId !== null
  useEffect(() => {
    if (viewerOpen) return
    function onKeyDown(event: KeyboardEvent) {
      if (event.ctrlKey || event.altKey || event.metaKey || event.defaultPrevented)
        return
      if (isTyping(event.target)) return
      const category = filterKeys[event.code]
      if (category === undefined) return
      event.preventDefault()
      inputRefs.current[category]?.focus()
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [viewerOpen])

  const total = summary.data?.total
  const filtered = tagIds.length > 0
  const others = (category: TagCategory) =>
    filterTags.filter((tag) => tag.category !== category).map((tag) => tag.name)

  return (
    <main className="bw-page bw-gallery">
      <div className="bw-page__body">
        <PageHeader eyebrow={t('eyebrow')} title={t('title')} />

        <section className="bw-gallery__filters" aria-label={t('filtersLabel')}>
          <div className="bw-gallery__inputs">
            {tagCategories.map((category) => {
              const otherNames = others(category)
              return (
                <TagChipInput
                  key={category}
                  id={`gallery-${category.toLowerCase()}`}
                  category={category}
                  label={t(`categories.${category}`, { ns: 'tags' })}
                  labelAside={<Kbd>{category === 'Places' ? 'L' : category[0]}</Kbd>}
                  placeholder={t(`placeholders.${category}`, { ns: 'tags' })}
                  tags={filterTags.filter((tag) => tag.category === category)}
                  onAdd={addFilter}
                  onRemove={removeFilter}
                  inputRef={(element) => {
                    inputRefs.current[category] = element
                  }}
                  allowCreate={false}
                  showStars
                  listHeader={
                    otherNames.length === 0
                      ? t('stillMatch')
                      : t('stillMatchWith', { names: otherNames.join(', ') })
                  }
                  suggestions={{
                    queryKey: galleryFacetsKey(tagIds, category),
                    fetch: (query, signal) =>
                      fetchGalleryFacets(tagIds, category, query, signal),
                  }}
                />
              )
            })}
          </div>

          <div className="bw-gallery__bar">
            <div className="bw-gallery__count" aria-live="polite">
              {total !== undefined && (
                <span>
                  <strong>
                    {t('resultCount', { count: total, formatted: formatNumber(total) })}
                  </strong>{' '}
                  <span className="bw-gallery__muted">
                    {filtered ? t('matchAll') : t('inGallery')}
                  </span>
                </span>
              )}
              {filtered && (
                <Button variant="ghost" size="sm" onClick={() => setFilter([])}>
                  {t('clearFilters')}
                </Button>
              )}
            </div>
            <div className="bw-gallery__sort">
              <span className="bw-gallery__muted">{t('sortedBy')}</span>
              <Tabs
                aria-label={t('sortLabel')}
                variant="line"
                tabs={[
                  { value: 'newest', label: t('sortNewest') },
                  { value: 'oldest', label: t('sortOldest') },
                ]}
                value={sort}
                onChange={(value) =>
                  go(
                    {
                      tagIds,
                      sort: value === 'oldest' ? 'oldest' : 'newest',
                      imageId: null,
                    },
                    { replace: true },
                  )
                }
              />
            </div>
          </div>
        </section>

        <GalleryResults
          status={pages.status}
          items={items}
          months={summary.data?.months}
          filtered={filtered}
          hasNextPage={pages.hasNextPage}
          isFetchingNextPage={pages.isFetchingNextPage}
          nextPageFailed={pages.isFetchNextPageError}
          onLoadMore={() => void pages.fetchNextPage()}
          onRetry={() => void pages.refetch()}
          onOpen={openImage}
          gridRef={gridRef}
        />

        <div className="bw-gallery__hints">
          <span>
            <Kbd>P</Kbd> <Kbd>L</Kbd> <Kbd>T</Kbd> {t('hints.filters')}
          </span>
          <span>
            <Kbd>←</Kbd> <Kbd>→</Kbd> <Kbd>↑</Kbd> <Kbd>↓</Kbd> {t('hints.move')}
          </span>
          <span>
            <Kbd>Enter</Kbd> {t('hints.open')}
          </span>
          <span>
            <Kbd>Backspace</Kbd> {t('hints.backspace')}
          </span>
        </div>
      </div>

      {imageId !== null && (
        <Viewer
          imageId={imageId}
          tagIds={tagIds}
          sort={sort}
          filterTags={filterTags}
          onNavigate={(id) =>
            go({ ...state, imageId: id }, { replace: true, state: location.state })
          }
          onClose={closeViewer}
          onShowOnly={(tag) => {
            remember([tag])
            setFilter([tag.id])
          }}
          onAddFilter={(tag) => {
            remember([tag])
            if (!tagIds.includes(tag.id))
              go(
                { ...state, tagIds: [...tagIds, tag.id] },
                { replace: true, state: location.state },
              )
          }}
        />
      )}
    </main>
  )
}

interface GalleryResultsProps {
  status: 'pending' | 'error' | 'success'
  items: InfiniteData<GalleryPageData>['pages'][number]['items']
  months: { year: number; month: number; count: number }[] | undefined
  filtered: boolean
  hasNextPage: boolean
  isFetchingNextPage: boolean
  nextPageFailed: boolean
  onLoadMore: () => void
  onRetry: () => void
  onOpen: (id: string) => void
  gridRef: Ref<ThumbnailGridHandle>
}

function GalleryResults({
  status,
  items,
  months,
  filtered,
  hasNextPage,
  isFetchingNextPage,
  nextPageFailed,
  onLoadMore,
  onRetry,
  onOpen,
  gridRef,
}: GalleryResultsProps) {
  const { t } = useTranslation('gallery')

  if (status === 'pending') {
    return (
      <div className="bw-gallery__state">
        <Spinner size={28} label={t('loading')} />
      </div>
    )
  }

  if (status === 'error') {
    return (
      <div className="bw-gallery__state" role="alert">
        <p>{t('loadFailed')}</p>
        <Button variant="outline" size="sm" onClick={onRetry}>
          {t('common.tryAgain', { ns: 'platform' })}
        </Button>
      </div>
    )
  }

  if (items.length === 0) {
    return filtered ? (
      <div className="bw-gallery__state">
        <h2>{t('noMatch.title')}</h2>
        <p>{t('noMatch.body')}</p>
      </div>
    ) : (
      <div className="bw-gallery__state">
        <h2>{t('empty.title')}</h2>
        <p>{t('empty.body')}</p>
        <div className="bw-gallery__links">
          <Link to="/queue">{t('empty.queue')}</Link>
          <Link to="/upload">{t('empty.upload')}</Link>
        </div>
      </div>
    )
  }

  return (
    <ThumbnailGrid
      ref={gridRef}
      items={items}
      months={months}
      hasNextPage={hasNextPage}
      isFetchingNextPage={isFetchingNextPage}
      nextPageFailed={nextPageFailed}
      onLoadMore={onLoadMore}
      onOpen={onOpen}
    />
  )
}
