import { useQueryClient } from '@tanstack/react-query'
import { CircleAlert, Copy, Pin, PinOff, TriangleAlert } from 'lucide-react'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'

import { isApiError } from '@/app/api/errors'
import { problemCode } from '@/app/api/problems'
import { formatDate, formatDateTime, formatNumber } from '@/app/i18n/formatters'
import { Button, Spinner, Toast } from '@/components/ui'
import { createNewTags, type Tag, type TagCategory } from '@/features/tags/api'
import { TagChipInput, type RecentTag } from '@/features/tags/TagChipInput'
import { formatBytes } from '@/features/upload/formatting'

import {
  previewUrl,
  rejectImage,
  restoreImage,
  validateImage,
  type QueueImage,
} from './api'
import { CompareDialog } from './CompareDialog'
import { FailedNotice } from './FailedNotice'
import { uniqueTags, useQueueSession } from './queueSession'
import { QueueStrip, type Decision } from './QueueStrip'
import { useQueueItems } from './useQueueItems'

import './QueuePage.css'

/** The UI undo window; the server keeps rejected images a little longer. */
export const undoSeconds = 8

const categories: readonly TagCategory[] = ['People', 'Places', 'Topics']

function Kbd({ children }: { children: string }) {
  return <kbd className="bw-kbd">{children}</kbd>
}

function isWorkable(item: QueueImage, decisions: Record<string, Decision>) {
  return item.status === 'Pending' && decisions[item.id] === undefined
}

interface UndoEntry {
  id: string
  fileName: string
}

export function QueuePage() {
  const { t } = useTranslation('queue')
  const queryClient = useQueryClient()
  const [session, dispatch] = useQueueSession()
  const [decisions, setDecisions] = useState<Record<string, Decision>>({})
  const [currentId, setCurrentId] = useState<string | null>(null)
  const [indexHint, setIndexHint] = useState(0)
  const queue = useQueueItems(indexHint)
  const [busy, setBusy] = useState(false)
  const [blockedId, setBlockedId] = useState<string | null>(null)
  const [undo, setUndo] = useState<UndoEntry | null>(null)
  const [message, setMessage] = useState<string | null>(null)
  const [comparing, setComparing] = useState(false)
  const inputRefs = useRef<Record<TagCategory, HTMLInputElement | null>>({
    People: null,
    Places: null,
    Topics: null,
  })

  const { items } = queue

  // The current image: the chosen one while it is workable, else the next
  // workable one after it (wrapping to the start for skipped images).
  const currentIndex = useMemo(() => {
    const chosen =
      currentId === null ? -1 : items.findIndex((item) => item.id === currentId)
    if (chosen >= 0 && isWorkable(items[chosen], decisions)) return chosen
    // From the chosen image onwards (it was just decided), else from the hint.
    const from = chosen >= 0 ? chosen + 1 : indexHint
    const after = items.findIndex(
      (item, index) => index >= from && isWorkable(item, decisions),
    )
    if (after >= 0) return after
    return items.findIndex((item) => isWorkable(item, decisions))
  }, [currentId, decisions, indexHint, items])
  const current = currentIndex >= 0 ? items[currentIndex] : undefined

  const tags = useMemo<Tag[]>(() => {
    if (current === undefined) return []
    return (
      session.drafts[current.id] ?? uniqueTags([...current.tags, ...session.pinned])
    )
  }, [current, session.drafts, session.pinned])

  const pinnedIds = useMemo(
    () => new Set(session.pinned.map((tag) => tag.id)),
    [session.pinned],
  )
  const recent = useMemo<RecentTag[]>(
    () =>
      session.recent.map(({ tag, usedAt }) => ({
        tag,
        imagesAgo: session.validations - usedAt,
      })),
    [session.recent, session.validations],
  )

  const focusPeople = useCallback(() => {
    // After the render that shows the new image.
    setTimeout(() => inputRefs.current.People?.focus(), 0)
  }, [])

  const moveTo = useCallback(
    (index: number, id: string | null) => {
      setIndexHint(index)
      setCurrentId(id)
      setBlockedId(null)
      focusPeople()
    },
    [focusPeople],
  )

  /** The next (or previous) workable image, wrapping around. */
  const neighbour = useCallback(
    (direction: 1 | -1, except?: string) => {
      const count = items.length
      for (let step = 1; step <= count; step++) {
        const index = (((currentIndex + direction * step) % count) + count) % count
        const item = items[index]
        if (item.id !== except && isWorkable(item, decisions)) return index
      }
      return -1
    },
    [currentIndex, decisions, items],
  )

  const advanceAfter = useCallback(
    (nextDecisions: Record<string, Decision>) => {
      const next = items.findIndex(
        (item, index) => index > currentIndex && isWorkable(item, nextDecisions),
      )
      const wrapped =
        next >= 0 ? next : items.findIndex((item) => isWorkable(item, nextDecisions))
      if (wrapped >= 0) moveTo(wrapped, items[wrapped].id)
      else moveTo(currentIndex + 1, null)
    },
    [currentIndex, items, moveTo],
  )

  const setTags = useCallback(
    (next: Tag[]) => {
      if (current === undefined) return
      dispatch({ type: 'draft', imageId: current.id, tags: next })
      if (next.length > 0) setBlockedId(null)
    },
    [current, dispatch],
  )

  const addTag = useCallback(
    (tag: Tag) => {
      setTags(uniqueTags([...tags, tag]))
      dispatch({ type: 'tagAdded', tag })
    },
    [dispatch, setTags, tags],
  )

  const removeTag = useCallback(
    (tag: Tag) => setTags(tags.filter((entry) => entry.id !== tag.id)),
    [setTags, tags],
  )

  const invalidateCounts = useCallback(() => {
    void queryClient.invalidateQueries({ queryKey: ['launcher'] })
    void queryClient.invalidateQueries({ queryKey: ['images', 'upload-summary'] })
  }, [queryClient])

  const handleFailure = useCallback(
    (error: unknown, image: QueueImage) => {
      const code = problemCode(error)
      if (
        code === 'image.not_pending' ||
        (isApiError(error) && error.kind === 'not-found')
      ) {
        queue.removeItem(image.id)
        queue.adjustRemaining(-1)
        setMessage(t('errors.decided'))
        focusPeople()
        return
      }
      if (isApiError(error) && error.problem?.errors?.tagIds !== undefined) {
        setMessage(t('errors.unknownTag'))
        return
      }
      setMessage(t('errors.generic'))
    },
    [focusPeople, queue, t],
  )

  const validate = useCallback(async () => {
    if (current === undefined || busy) return
    if (tags.length === 0) {
      setBlockedId(current.id)
      inputRefs.current.People?.focus()
      return
    }
    setBusy(true)
    setMessage(null)
    try {
      // Tags typed as new are created only now, so a typo dropped before
      // validating never reaches the server.
      const { tags: final, created } = await createNewTags(tags)
      if (Object.keys(created).length > 0) {
        dispatch({ type: 'tagsCreated', created })
        void queryClient.invalidateQueries({ queryKey: ['tags'] })
      }
      await validateImage(
        current.id,
        final.map((tag) => tag.id),
      )
      const nextDecisions = { ...decisions, [current.id]: 'validated' as const }
      setDecisions(nextDecisions)
      dispatch({ type: 'validated', imageId: current.id, tags: final })
      queue.adjustRemaining(-1)
      invalidateCounts()
      advanceAfter(nextDecisions)
    } catch (error) {
      handleFailure(error, current)
    } finally {
      setBusy(false)
    }
  }, [
    advanceAfter,
    busy,
    current,
    decisions,
    dispatch,
    handleFailure,
    invalidateCounts,
    queryClient,
    queue,
    tags,
  ])

  const reject = useCallback(async () => {
    if (current === undefined || busy) return
    setBusy(true)
    setMessage(null)
    try {
      await rejectImage(current.id)
      const nextDecisions = { ...decisions, [current.id]: 'rejected' as const }
      setDecisions(nextDecisions)
      dispatch({ type: 'rejected', imageId: current.id })
      queue.adjustRemaining(-1)
      setUndo({ id: current.id, fileName: current.fileName })
      setComparing(false)
      invalidateCounts()
      advanceAfter(nextDecisions)
    } catch (error) {
      handleFailure(error, current)
    } finally {
      setBusy(false)
    }
  }, [
    advanceAfter,
    busy,
    current,
    decisions,
    dispatch,
    handleFailure,
    invalidateCounts,
    queue,
  ])

  const undoReject = useCallback(async () => {
    if (undo === null) return
    const entry = undo
    setUndo(null)
    try {
      await restoreImage(entry.id)
      setDecisions((previous) => {
        const next = { ...previous }
        delete next[entry.id]
        return next
      })
      dispatch({ type: 'restored' })
      queue.adjustRemaining(1)
      invalidateCounts()
      const index = items.findIndex((item) => item.id === entry.id)
      moveTo(Math.max(index, 0), entry.id)
    } catch (error) {
      setMessage(
        isApiError(error) && error.kind === 'not-found'
          ? t('errors.restoreTooLate')
          : t('errors.generic'),
      )
    }
  }, [dispatch, invalidateCounts, items, moveTo, queue, t, undo])

  const skip = useCallback(
    (direction: 1 | -1) => {
      const index = neighbour(direction)
      if (index >= 0) moveTo(index, items[index].id)
    },
    [items, moveTo, neighbour],
  )

  const copyPrevious = useCallback(() => {
    if (session.previous === null || current === undefined) return
    setTags(uniqueTags([...tags, ...session.previous]))
  }, [current, session.previous, setTags, tags])

  const togglePin = useCallback(() => {
    const tag = session.lastAdded
    if (tag === null) return
    dispatch({ type: 'togglePin' })
    // Pinning adds it here too; it is normally present already.
    if (
      !pinnedIds.has(tag.id) &&
      current !== undefined &&
      !tags.some((entry) => entry.id === tag.id)
    ) {
      setTags([...tags, tag])
    }
  }, [current, dispatch, pinnedIds, session.lastAdded, setTags, tags])

  // Keyboard-first: every new current image starts in the People input.
  const currentImageId = current?.id
  useEffect(() => {
    if (currentImageId !== undefined) inputRefs.current.People?.focus()
  }, [currentImageId])

  // The undo toast disappears after the UI grace period.
  useEffect(() => {
    if (undo === null) return
    const timer = setTimeout(() => setUndo(null), undoSeconds * 1000)
    return () => clearTimeout(timer)
  }, [undo])

  // Preload the next preview so "validate and next" shows it at once.
  const nextIndex = neighbour(1, current?.id)
  const nextId = nextIndex >= 0 ? items[nextIndex].id : null
  useEffect(() => {
    if (nextId === null) return
    const image = new Image()
    image.src = previewUrl(nextId)
  }, [nextId])

  // Queue keyboard map (REQUIREMENTS 9). These work inside the tag inputs too.
  const handlers = useRef({
    validate,
    reject,
    undoReject,
    skip,
    copyPrevious,
    togglePin,
  })
  useEffect(() => {
    handlers.current = { validate, reject, undoReject, skip, copyPrevious, togglePin }
  })
  const undoActive = undo !== null
  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (comparing || event.defaultPrevented) return
      const ctrl = event.ctrlKey || event.metaKey
      const run = (action: () => unknown) => {
        event.preventDefault()
        void action()
      }
      if (ctrl && !event.altKey && event.key === 'Enter') run(handlers.current.validate)
      else if (ctrl && !event.altKey && event.key === 'Delete')
        run(handlers.current.reject)
      else if (ctrl && !event.shiftKey && event.code === 'KeyZ' && undoActive)
        run(handlers.current.undoReject)
      else if (ctrl && !event.altKey && event.code === 'KeyD')
        run(handlers.current.copyPrevious)
      else if (event.altKey && !ctrl && event.code === 'KeyP')
        run(handlers.current.togglePin)
      else if (event.altKey && !ctrl && event.key === 'ArrowRight')
        run(() => handlers.current.skip(1))
      else if (event.altKey && !ctrl && event.key === 'ArrowLeft')
        run(() => handlers.current.skip(-1))
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [comparing, undoActive])

  const total = session.done + queue.remaining
  const blocked = current !== undefined && blockedId === current.id
  const processingCount = items.filter((item) => item.status === 'Processing').length

  const header = (
    <div className="bw-queue__header">
      <div>
        <div className="armali-eyebrow">{t('eyebrow')}</div>
        <h1>{t('title')}</h1>
      </div>
      <div className="bw-queue__progress">
        <span>
          <strong>{formatNumber(session.done)}</strong>{' '}
          <span className="bw-queue__muted">
            {t('progressOf', { total: formatNumber(total) })}
          </span>
        </span>
        <span
          className="bw-queue__bar"
          role="progressbar"
          aria-label={t('progressLabel')}
          aria-valuemin={0}
          aria-valuemax={Math.max(total, 1)}
          aria-valuenow={session.done}
          aria-valuetext={t('progress', {
            done: formatNumber(session.done),
            total: formatNumber(total),
          })}
        >
          <span
            style={{ width: `${total === 0 ? 0 : (session.done / total) * 100}%` }}
          />
        </span>
      </div>
    </div>
  )

  if (queue.status !== 'ready') {
    return (
      <main className="bw-queue">
        {header}
        <div className="bw-queue__state">
          {queue.status === 'loading' ? (
            <Spinner size={32} label={t('loading')} />
          ) : (
            <>
              <p>{t('loadFailed')}</p>
              <Button variant="outline" onClick={() => void queue.reload()}>
                {t('retry')}
              </Button>
            </>
          )}
        </div>
      </main>
    )
  }

  const failedNotice = <FailedNotice count={queue.failed} onChanged={queue.setFailed} />

  if (current === undefined) {
    return (
      <main className="bw-queue">
        {header}
        <div className="bw-queue__state">
          {failedNotice}
          {processingCount > 0 ? (
            <>
              <Spinner size={32} label="" aria-hidden="true" />
              <h2>{t('waiting.title', { count: processingCount })}</h2>
              <p>{t('waiting.body')}</p>
            </>
          ) : (
            <>
              <h2>{t('empty.title')}</h2>
              <p>{t('empty.body')}</p>
              <div className="bw-queue__links">
                <Link className="bw-queue__link" to="/upload">
                  {t('empty.upload')}
                </Link>
                <Link className="bw-queue__link" to="/">
                  {t('empty.launcher')}
                </Link>
              </div>
            </>
          )}
        </div>
        {undo !== null && (
          <UndoToast
            entry={undo}
            onUndo={() => void undoReject()}
            onClose={() => setUndo(null)}
          />
        )}
      </main>
    )
  }

  const details = [
    current.capturedAt !== null
      ? t('meta.captured', { date: formatDateTime(current.capturedAt) })
      : t('meta.noCapture'),
    current.width !== null && current.height !== null
      ? t('meta.dimensions', { width: current.width, height: current.height })
      : null,
    formatBytes(current.sizeBytes),
  ]
    .filter((value) => value !== null)
    .join(' · ')

  const duplicate = current.duplicate

  return (
    <main className="bw-queue">
      {header}
      <div className="bw-queue__layout">
        <section className="bw-queue__main" aria-label={t('current')}>
          {failedNotice}
          <div className="bw-queue__stage">
            <img key={current.id} src={previewUrl(current.id)} alt={current.fileName} />
          </div>

          {undo !== null && (
            <UndoToast
              entry={undo}
              onUndo={() => void undoReject()}
              onClose={() => setUndo(null)}
            />
          )}
          {message !== null && (
            <div className="bw-queue__message">
              <Toast
                tone="gold"
                role="alert"
                onClose={() => setMessage(null)}
                closeLabel={t('common.close', { ns: 'platform' })}
              >
                {message}
              </Toast>
            </div>
          )}

          <div className="bw-queue__next">
            <div className="bw-queue__next-head">
              <span className="armali-eyebrow">{t('strip.title')}</span>
              <span>
                <Kbd>Alt+←</Kbd> <Kbd>Alt+→</Kbd> {t('strip.skipHint')}
              </span>
            </div>
            <QueueStrip
              items={items}
              decisions={decisions}
              currentIndex={currentIndex}
              onSelect={(id) =>
                moveTo(
                  items.findIndex((item) => item.id === id),
                  id,
                )
              }
            />
          </div>
        </section>

        <aside className="bw-queue__panel" aria-label={t('panel')}>
          <div>
            <h2 className="bw-queue__file">{current.fileName}</h2>
            <p className="bw-queue__details">{details}</p>
          </div>

          {duplicate !== null && (
            <div className="bw-queue__duplicate" role="status">
              <div className="bw-queue__duplicate-title">
                <TriangleAlert size={16} aria-hidden="true" />
                {t('duplicate.title')}
              </div>
              <p>
                {duplicate.status === 'Validated' && duplicate.validatedAt !== null
                  ? t('duplicate.validated', {
                      date: formatDate(duplicate.validatedAt),
                    })
                  : t('duplicate.pending')}
              </p>
              <div className="bw-queue__duplicate-actions">
                <Button variant="outline" size="sm" onClick={() => setComparing(true)}>
                  {t('duplicate.compare')}
                </Button>
                <Button
                  variant="danger"
                  size="sm"
                  disabled={busy}
                  onClick={() => void reject()}
                >
                  {t('duplicate.discard')}
                </Button>
              </div>
            </div>
          )}

          {session.pinned.length > 0 ? (
            <div className="bw-queue__pin">
              <Pin size={14} aria-hidden="true" />
              <span>
                <strong>{t('pin.label')}</strong>{' '}
                {t('pin.body', {
                  count: session.pinned.length,
                  names: session.pinned.map((tag) => tag.name).join(', '),
                })}
              </span>
              <Kbd>Alt+P</Kbd>
              {session.pinned.map((tag) => (
                <button
                  key={tag.id}
                  type="button"
                  className="bw-queue__unpin"
                  aria-label={t('pin.unpin', { name: tag.name })}
                  title={t('pin.unpin', { name: tag.name })}
                  onClick={() => dispatch({ type: 'unpin', tagId: tag.id })}
                >
                  <PinOff size={14} aria-hidden="true" />
                </button>
              ))}
            </div>
          ) : (
            <p className="bw-queue__pin">
              {t('pin.none')} <Kbd>Alt+P</Kbd> {t('pin.noneHint')}
            </p>
          )}

          {categories.map((category, index) => (
            <TagChipInput
              key={`${current.id}-${category}`}
              id={`queue-${category.toLowerCase()}`}
              category={category}
              label={t(`categories.${category}`, { ns: 'tags' })}
              labelAside={index === 0 ? <Kbd>Tab</Kbd> : undefined}
              placeholder={t(`placeholders.${category}`, { ns: 'tags' })}
              tags={tags.filter((tag) => tag.category === category)}
              pinnedIds={pinnedIds}
              recent={recent}
              onAdd={addTag}
              onRemove={removeTag}
              inputRef={(element) => {
                inputRefs.current[category] = element
              }}
              describedBy={index === 0 && blocked ? 'bw-queue-blocked' : undefined}
            />
          ))}

          <button
            type="button"
            className="bw-queue__copy"
            disabled={session.previous === null || session.previous.length === 0}
            onClick={copyPrevious}
          >
            <Copy size={16} aria-hidden="true" />
            <span className="bw-queue__copy-body">
              <strong>{t('copy.title')}</strong>
              <span>
                {session.previous !== null && session.previous.length > 0
                  ? session.previous.map((tag) => tag.name).join(' · ')
                  : t('copy.empty')}
              </span>
            </span>
            <Kbd>Ctrl+D</Kbd>
          </button>

          <div className="bw-queue__actions">
            {blocked && (
              <div id="bw-queue-blocked" className="bw-queue__blocked" role="alert">
                <CircleAlert size={18} aria-hidden="true" />
                <span>
                  <strong>{t('blocked.title')}</strong>
                  <br />
                  {t('blocked.body')}
                </span>
              </div>
            )}
            <div className="bw-queue__buttons">
              <Button
                variant="danger"
                size="lg"
                disabled={busy}
                onClick={() => void reject()}
              >
                {t('actions.reject')}
              </Button>
              <Button
                variant="primary"
                size="lg"
                block
                disabled={busy || tags.length === 0}
                onClick={() => void validate()}
              >
                {t('actions.validate')}
              </Button>
            </div>
            <div className="bw-queue__hints">
              <span>
                <Kbd>Ctrl+Del</Kbd> {t('actions.rejectHint')}
              </span>
              <span>
                <Kbd>Ctrl+Enter</Kbd>{' '}
                {blocked ? t('actions.validateBlockedHint') : t('actions.validateHint')}
              </span>
            </div>
            <div className="bw-queue__hints">
              <span>
                <Kbd>Enter</Kbd> {t('actions.inputHint')} · <Kbd>Tab</Kbd>{' '}
                {t('actions.tabHint')} · <Kbd>Backspace</Kbd>{' '}
                {t('actions.backspaceHint')}
              </span>
            </div>
          </div>
        </aside>
      </div>

      {comparing && (
        <CompareDialog
          image={current}
          onClose={() => {
            setComparing(false)
            focusPeople()
          }}
          onDiscard={() => void reject()}
        />
      )}
    </main>
  )
}

function UndoToast({
  entry,
  onUndo,
  onClose,
}: {
  entry: UndoEntry
  onUndo: () => void
  onClose: () => void
}) {
  const { t } = useTranslation('queue')
  return (
    <div className="bw-queue__undo">
      <Toast
        tone="danger"
        title={t('undo.title', { name: entry.fileName })}
        onClose={onClose}
        closeLabel={t('common.close', { ns: 'platform' })}
      >
        {t('undo.body', { seconds: undoSeconds })}{' '}
        <button type="button" className="bw-queue__undo-action" onClick={onUndo}>
          {t('undo.action')}
        </button>{' '}
        <Kbd>Ctrl+Z</Kbd>
      </Toast>
    </div>
  )
}
