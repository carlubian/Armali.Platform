import {
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
  type InfiniteData,
} from '@tanstack/react-query'
import { ChevronLeft, ChevronRight, Star, X } from 'lucide-react'
import { useCallback, useEffect, useRef, useState } from 'react'
import type { MouseEvent } from 'react'
import { useTranslation } from 'react-i18next'

import { isApiError } from '@/app/api/errors'
import { formatDate, formatDateTime, formatNumber } from '@/app/i18n/formatters'
import { Button, Dialog, IconButton, Spinner, Toast } from '@/components/ui'
import { previewUrl } from '@/features/queue/api'
import { setTagStar, tagCategories, type Tag } from '@/features/tags/api'
import { formatBytes } from '@/features/upload/formatting'

import {
  deleteImage,
  fetchGalleryImage,
  fetchGalleryPosition,
  galleryImageKey,
  galleryLink,
  galleryPositionKey,
  originalUrl,
  type GalleryImageDetail,
  type GalleryPage,
  type GallerySort,
  type ImageTag,
} from './api'
import { ViewerTagEditor } from './ViewerTagEditor'
import { ZoomableImage } from './ZoomableImage'

import './Viewer.css'

interface ViewerProps {
  imageId: string
  tagIds: readonly string[]
  sort: GallerySort
  /** The filter tags, for the header summary. */
  filterTags: readonly Tag[]
  onNavigate: (id: string) => void
  onClose: () => void
  /** Chip click: the gallery filtered by only that tag. */
  onShowOnly: (tag: Tag) => void
  /** Chip Ctrl+click: add the tag to the current filter. */
  onAddFilter: (tag: Tag) => void
}

interface Notice {
  tone: 'success' | 'danger'
  text: string
}

function Kbd({ children }: { children: string }) {
  return <kbd className="bw-kbd">{children}</kbd>
}

function isTyping(target: EventTarget | null): boolean {
  return (
    target instanceof HTMLElement &&
    (target.isContentEditable ||
      ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName))
  )
}

/**
 * The viewer (REQUIREMENTS 7): the preview of one image over the gallery, its
 * position in the filtered set, previous / next with the neighbours preloaded,
 * tag chips (click to filter by the tag, Ctrl+click to add it, star toggle),
 * download, delete, tag editing, and wheel zoom with drag to pan.
 * Keys: ← → E D S Esc, and + − 0 for the zoom.
 */
export function Viewer({
  imageId,
  tagIds,
  sort,
  filterTags,
  onNavigate,
  onClose,
  onShowOnly,
  onAddFilter,
}: ViewerProps) {
  const { t } = useTranslation('gallery')
  const queryClient = useQueryClient()
  const rootRef = useRef<HTMLDivElement>(null)
  const panelRef = useRef<HTMLElement>(null)
  const downloadRef = useRef<HTMLAnchorElement>(null)
  // Editing belongs to one image: moving on (or a reload of the address) ends it.
  const [editingId, setEditingId] = useState<string | null>(null)
  const editing = editingId === imageId
  const [deleting, setDeleting] = useState(false)
  const [notice, setNotice] = useState<Notice | null>(null)
  const focusedTagId = useRef<string | null>(null)
  // Saved tag edits change what the gallery behind shows: refresh it on close.
  const galleryChanged = useRef(false)

  const image = useQuery({
    queryKey: galleryImageKey(imageId),
    queryFn: ({ signal }) => fetchGalleryImage(imageId, signal),
    retry: (count, error) =>
      !(isApiError(error) && error.kind === 'not-found') && count < 2,
  })
  const position = useQuery({
    queryKey: galleryPositionKey(imageId, tagIds, sort),
    queryFn: ({ signal }) => fetchGalleryPosition(imageId, tagIds, sort, signal),
    placeholderData: keepPreviousData,
    retry: (count, error) =>
      !(isApiError(error) && error.kind === 'not-found') && count < 2,
  })
  const current = position.isPlaceholderData ? undefined : position.data
  const previousId = current?.previousId ?? null
  const nextId = current?.nextId ?? null

  // Preload the neighbours: preview bytes and detail.
  useEffect(() => {
    for (const id of [previousId, nextId]) {
      if (id === null) continue
      const preload = new Image()
      preload.src = previewUrl(id)
      void queryClient.prefetchQuery({
        queryKey: galleryImageKey(id),
        queryFn: ({ signal }) => fetchGalleryImage(id, signal),
        staleTime: 30_000,
      })
    }
  }, [nextId, previousId, queryClient])

  // A full-screen layer: the page behind stops scrolling, focus starts here.
  useEffect(() => {
    const root = document.documentElement
    const overflow = root.style.overflow
    root.style.overflow = 'hidden'
    rootRef.current?.focus()
    return () => {
      root.style.overflow = overflow
    }
  }, [])

  useEffect(
    () => () => {
      if (galleryChanged.current)
        void queryClient.invalidateQueries({ queryKey: ['gallery', 'pages'] })
    },
    [queryClient],
  )

  const patchImage = useCallback(
    (update: (detail: GalleryImageDetail) => GalleryImageDetail) =>
      queryClient.setQueryData<GalleryImageDetail>(galleryImageKey(imageId), (old) =>
        old === undefined ? old : update(old),
      ),
    [imageId, queryClient],
  )

  const star = useMutation({
    mutationFn: (tag: ImageTag) => setTagStar(tag.id, !tag.starredToday),
    onSuccess: (state) => {
      // Every cached image carrying the tag shows the new total.
      queryClient.setQueriesData<GalleryImageDetail>(
        { queryKey: ['gallery', 'image'] },
        (old) =>
          old === undefined
            ? old
            : {
                ...old,
                tags: old.tags.map((tag) =>
                  tag.id === state.id
                    ? {
                        ...tag,
                        starCount: state.starCount,
                        starredToday: state.starredToday,
                      }
                    : tag,
                ),
              },
      )
      void queryClient.invalidateQueries({ queryKey: ['tags'] })
      void queryClient.invalidateQueries({ queryKey: ['gallery', 'summary'] })
      void queryClient.invalidateQueries({ queryKey: ['gallery', 'facets'] })
    },
    onError: () => setNotice({ tone: 'danger', text: t('viewer.starFailed') }),
  })

  const remove = useMutation({
    mutationFn: () => deleteImage(imageId),
    onSuccess: () => {
      const name = image.data?.fileName ?? ''
      // Take it out of the loaded pages in place (no refetch of every page).
      queryClient.setQueriesData<InfiniteData<GalleryPage>>(
        { queryKey: ['gallery', 'pages'] },
        (old) =>
          old === undefined
            ? old
            : {
                ...old,
                pages: old.pages.map((page) => ({
                  ...page,
                  items: page.items.filter((item) => item.id !== imageId),
                })),
              },
      )
      queryClient.removeQueries({ queryKey: galleryImageKey(imageId) })
      void queryClient.invalidateQueries({ queryKey: ['gallery', 'summary'] })
      void queryClient.invalidateQueries({ queryKey: ['gallery', 'position'] })
      void queryClient.invalidateQueries({ queryKey: ['gallery', 'facets'] })
      void queryClient.invalidateQueries({ queryKey: ['tags'] })
      void queryClient.invalidateQueries({ queryKey: ['launcher'] })
      setDeleting(false)
      setNotice({ tone: 'success', text: t('viewer.deleted', { name }) })
      const next = nextId ?? previousId
      if (next !== null) onNavigate(next)
      else onClose()
    },
  })

  const download = useCallback(() => downloadRef.current?.click(), [])
  const starFocused = useCallback(() => {
    const id = focusedTagId.current
    if (id === null || !panelRef.current?.contains(document.activeElement)) return
    const tag = image.data?.tags.find((entry) => entry.id === id)
    if (tag !== undefined && !star.isPending) star.mutate(tag)
  }, [image.data, star])

  // Viewer keys (REQUIREMENTS 9). Editing and the delete dialog have their own.
  useEffect(() => {
    if (editing || deleting) return
    function onKeyDown(event: KeyboardEvent) {
      if (event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey)
        return
      if (isTyping(event.target)) return
      const run = (action: () => void) => {
        event.preventDefault()
        action()
      }
      switch (event.key) {
        case 'ArrowLeft':
          if (previousId !== null) run(() => onNavigate(previousId))
          break
        case 'ArrowRight':
          if (nextId !== null) run(() => onNavigate(nextId))
          break
        case 'Escape':
          run(onClose)
          break
        case 'e':
        case 'E':
          if (image.data !== undefined) run(() => setEditingId(imageId))
          break
        case 'd':
        case 'D':
          if (image.data !== undefined) run(download)
          break
        case 's':
        case 'S':
          run(starFocused)
          break
        default:
          break
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [
    deleting,
    download,
    editing,
    image.data,
    imageId,
    nextId,
    onClose,
    onNavigate,
    previousId,
    starFocused,
  ])

  const detail = image.data
  const gone =
    image.isError && isApiError(image.error) && image.error.kind === 'not-found'

  const filterSummary =
    filterTags.length === 0
      ? t('viewer.allImages')
      : t('viewer.filteredBy', { names: filterTags.map((tag) => tag.name).join(' · ') })

  const onChipClick = (event: MouseEvent<HTMLAnchorElement>, tag: Tag) => {
    // Middle click and Shift+click keep the browser's own behaviour.
    if (event.button !== 0 || event.shiftKey || event.altKey) return
    event.preventDefault()
    if (event.ctrlKey || event.metaKey) onAddFilter(tag)
    else onShowOnly(tag)
  }

  const metadata =
    detail === undefined
      ? null
      : [
          detail.capturedAt !== null
            ? t('viewer.captured', { date: formatDateTime(detail.capturedAt) })
            : t('viewer.noCapture', { date: formatDate(detail.uploadedAt) }),
          detail.fileName,
          formatBytes(detail.sizeBytes),
        ].join(' · ')

  return (
    <div
      ref={rootRef}
      className="bw-viewer"
      role="dialog"
      aria-modal="true"
      aria-label={editing ? t('viewer.editingLabel') : t('viewer.label')}
      tabIndex={-1}
    >
      <div className="bw-viewer__inner">
        <header className="bw-viewer__header">
          <div className="bw-viewer__where">
            {position.data?.position != null ? (
              <span
                className="bw-viewer__position"
                aria-label={t('viewer.position', {
                  position: formatNumber(position.data.position),
                  total: formatNumber(position.data.total),
                })}
              >
                {formatNumber(position.data.position)}{' '}
                <span aria-hidden="true">/ {formatNumber(position.data.total)}</span>
              </span>
            ) : (
              position.data !== undefined && (
                <span className="bw-viewer__outside" role="status">
                  {t('viewer.notInFilter')}
                </span>
              )
            )}
            <span className="bw-viewer__divider" aria-hidden="true" />
            <span>{editing ? t('edit.pausedHint') : filterSummary}</span>
          </div>
          <div className="bw-viewer__actions">
            {!editing && detail !== undefined && (
              <>
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => setEditingId(imageId)}
                >
                  {t('viewer.editTags')} <Kbd>E</Kbd>
                </Button>
                <a
                  ref={downloadRef}
                  className="bw-viewer__download"
                  href={originalUrl(imageId)}
                  download={detail.fileName}
                >
                  {t('viewer.download')} <Kbd>D</Kbd>
                </a>
                <Button variant="danger" size="sm" onClick={() => setDeleting(true)}>
                  {t('viewer.delete')}
                </Button>
              </>
            )}
            <IconButton
              label={t('viewer.close')}
              icon={<X size={18} aria-hidden="true" />}
              onClick={onClose}
            />
          </div>
        </header>

        <div className="bw-viewer__stage">
          {!editing && (
            <button
              type="button"
              className="bw-viewer__nav"
              aria-label={t('viewer.previous')}
              disabled={previousId === null}
              onClick={() => previousId !== null && onNavigate(previousId)}
            >
              <ChevronLeft size={24} aria-hidden="true" />
            </button>
          )}
          <div
            className={['bw-viewer__frame', editing ? 'bw-viewer__frame--editing' : '']
              .filter(Boolean)
              .join(' ')}
          >
            {gone ? (
              <p className="bw-viewer__message" role="alert">
                {t('viewer.gone')}
              </p>
            ) : image.isError ? (
              <p className="bw-viewer__message" role="alert">
                {t('viewer.loadFailed')}
              </p>
            ) : detail === undefined ? (
              <Spinner size={32} label={t('loading')} />
            ) : (
              <ZoomableImage
                key={imageId}
                imageId={imageId}
                alt={detail.fileName}
                originalWidth={detail.width}
                keysActive={!deleting}
              />
            )}
          </div>
          {!editing && (
            <button
              type="button"
              className="bw-viewer__nav"
              aria-label={t('viewer.next')}
              disabled={nextId === null}
              onClick={() => nextId !== null && onNavigate(nextId)}
            >
              <ChevronRight size={24} aria-hidden="true" />
            </button>
          )}
        </div>

        {detail !== undefined && editing && (
          <ViewerTagEditor
            key={imageId}
            image={detail}
            onCancel={() => {
              setEditingId(null)
              rootRef.current?.focus()
            }}
            onSaved={(saved) => {
              patchImage(() => saved)
              galleryChanged.current = true
              void queryClient.invalidateQueries({ queryKey: ['gallery', 'summary'] })
              void queryClient.invalidateQueries({ queryKey: ['gallery', 'position'] })
              void queryClient.invalidateQueries({ queryKey: ['gallery', 'facets'] })
              void queryClient.invalidateQueries({ queryKey: ['tags'] })
              setEditingId(null)
              setNotice({ tone: 'success', text: t('edit.saved') })
              rootRef.current?.focus()
            }}
          />
        )}

        {detail !== undefined && !editing && (
          <section
            ref={panelRef}
            className="bw-viewer__tags"
            aria-label={t('viewer.tagsLabel')}
          >
            <div className="bw-viewer__groups">
              {tagCategories.map((category) => {
                const tags = detail.tags.filter((tag) => tag.category === category)
                if (tags.length === 0) return null
                return (
                  <div
                    key={category}
                    className={`bw-viewer__group bw-viewer__group--${category.toLowerCase()}`}
                  >
                    <span className="armali-eyebrow">
                      {t(`categories.${category}`, { ns: 'tags' })}
                    </span>
                    {tags.map((tag) => (
                      <span key={tag.id} className="bw-vtag">
                        <a
                          href={galleryLink([tag.id], sort)}
                          title={t('viewer.showOnly', { name: tag.name })}
                          onClick={(event) => onChipClick(event, tag)}
                          onFocus={() => {
                            focusedTagId.current = tag.id
                          }}
                        >
                          {tag.name}
                        </a>
                        <button
                          type="button"
                          className={tag.starredToday ? 'bw-vtag__star--on' : undefined}
                          aria-pressed={tag.starredToday}
                          aria-label={
                            tag.starredToday
                              ? t('viewer.starUndo', { count: tag.starCount })
                              : t('viewer.starGive', {
                                  name: tag.name,
                                  count: tag.starCount,
                                })
                          }
                          disabled={star.isPending && star.variables.id === tag.id}
                          onFocus={() => {
                            focusedTagId.current = tag.id
                          }}
                          onClick={() => star.mutate(tag)}
                        >
                          <Star
                            size={14}
                            aria-hidden="true"
                            fill={tag.starredToday ? 'currentColor' : 'none'}
                          />
                          {formatNumber(tag.starCount)}
                        </button>
                      </span>
                    ))}
                  </div>
                )
              })}
            </div>
            <div className="bw-viewer__meta">
              <span>{metadata}</span>
              <span>{t('viewer.tagHelp')}</span>
            </div>
          </section>
        )}

        {!editing && (
          <div className="bw-viewer__hints">
            <span>
              <Kbd>←</Kbd> <Kbd>→</Kbd> {t('viewer.hintMove')}
            </span>
            <span>
              <Kbd>S</Kbd> {t('viewer.hintStar')}
            </span>
            <span>{t('viewer.hintZoom')}</span>
            <span>
              <Kbd>Esc</Kbd> {t('viewer.hintClose')}
            </span>
          </div>
        )}
      </div>

      {deleting && detail !== undefined && (
        <Dialog
          open
          title={t('viewer.deleteTitle')}
          onClose={() => setDeleting(false)}
          closeLabel={t('common.close', { ns: 'platform' })}
          width={460}
          footer={
            <>
              <Button variant="ghost" onClick={() => setDeleting(false)}>
                {t('common.cancel', { ns: 'platform' })}
              </Button>
              <Button
                variant="danger"
                disabled={remove.isPending}
                onClick={() => remove.mutate()}
              >
                {remove.isPending
                  ? t('viewer.deleteSubmitting')
                  : t('viewer.deleteSubmit')}
              </Button>
            </>
          }
        >
          <p>{t('viewer.deleteBody', { name: detail.fileName })}</p>
          {remove.isError && (
            <p className="bw-alert" role="alert">
              {t('viewer.deleteFailed')}
            </p>
          )}
        </Dialog>
      )}

      {notice !== null && (
        <div className="bw-toast-dock">
          <Toast
            tone={notice.tone}
            role={notice.tone === 'danger' ? 'alert' : 'status'}
            onClose={() => setNotice(null)}
            closeLabel={t('common.close', { ns: 'platform' })}
          >
            {notice.text}
          </Toast>
        </div>
      )}
    </div>
  )
}
