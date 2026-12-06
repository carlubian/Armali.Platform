import { useQuery } from '@tanstack/react-query'
import { MoreHorizontal, Star } from 'lucide-react'
import { useEffect, useId, useRef, useState } from 'react'
import type { KeyboardEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'

import { formatNumber } from '@/app/i18n/formatters'
import { galleryLink } from '@/features/gallery/api'
import { thumbnailUrl } from '@/features/upload/api'

import {
  fetchTagDeletionPreview,
  tagDeletionQueryKey,
  type TagCard as TagCardData,
} from './api'

export type TagAction = 'rename' | 'merge' | 'delete'

interface TagCardProps {
  tag: TagCardData
  starPending: boolean
  onToggleStar: (tag: TagCardData) => void
  onAction: (action: TagAction, tag: TagCardData) => void
}

/**
 * One tag of the Tags view: cover (or "No images yet"), name, validated image
 * count, today's star toggle, and the Rename / Merge / Delete menu. The whole
 * card links to the gallery filtered by the tag (the name's link is stretched
 * over the card; the star and the menu sit above it).
 */
export function TagCard({ tag, starPending, onToggleStar, onAction }: TagCardProps) {
  const { t } = useTranslation('tags')
  return (
    <article className="bw-tag-card">
      {tag.coverImageId === null ? (
        <div className="bw-tag-card__cover bw-tag-card__cover--empty">
          {t('view.noImages')}
        </div>
      ) : (
        <img
          className="bw-tag-card__cover"
          src={thumbnailUrl(tag.coverImageId)}
          alt=""
          loading="lazy"
          decoding="async"
        />
      )}
      <div className="bw-tag-card__body">
        <div className="bw-tag-card__text">
          <h3 className="bw-tag-card__name">
            <Link className="bw-tag-card__link" to={galleryLink([tag.id])}>
              {tag.name}
            </Link>
          </h3>
          <div className="bw-tag-card__count">
            {t('view.imageCount', {
              count: tag.imageCount,
              formatted: formatNumber(tag.imageCount),
            })}
          </div>
        </div>
        <StarToggle
          name={tag.name}
          starCount={tag.starCount}
          starredToday={tag.starredToday}
          pending={starPending}
          onToggle={() => onToggleStar(tag)}
        />
      </div>
      <TagCardMenu tag={tag} onAction={onAction} />
    </article>
  )
}

interface StarToggleProps {
  name: string
  starCount: number
  starredToday: boolean
  pending: boolean
  onToggle: () => void
}

/** Star total with today's star: filled when given today, click again to undo. */
export function StarToggle({
  name,
  starCount,
  starredToday,
  pending,
  onToggle,
}: StarToggleProps) {
  const { t } = useTranslation('tags')
  return (
    <button
      type="button"
      className={['bw-star', starredToday ? 'bw-star--on' : '']
        .filter(Boolean)
        .join(' ')}
      aria-label={starredToday ? t('view.starUndo') : t('view.starGive', { name })}
      aria-pressed={starredToday}
      disabled={pending}
      onClick={onToggle}
    >
      <Star
        size={14}
        aria-hidden="true"
        fill={starredToday ? 'currentColor' : 'none'}
      />
      {formatNumber(starCount)}
    </button>
  )
}

function TagCardMenu({
  tag,
  onAction,
}: {
  tag: TagCardData
  onAction: (action: TagAction, tag: TagCardData) => void
}) {
  const { t } = useTranslation('tags')
  const [open, setOpen] = useState(false)
  const menuId = useId()
  const rootRef = useRef<HTMLDivElement>(null)
  const triggerRef = useRef<HTMLButtonElement>(null)
  const menuRef = useRef<HTMLDivElement>(null)

  // The delete hint needs the requeue count, asked for only when the menu opens.
  const preview = useQuery({
    queryKey: tagDeletionQueryKey(tag.id),
    queryFn: ({ signal }) => fetchTagDeletionPreview(tag.id, signal),
    enabled: open && tag.imageCount > 0,
    staleTime: 15_000,
  })

  useEffect(() => {
    if (!open) return
    menuRef.current?.querySelector<HTMLElement>('[role="menuitem"]')?.focus()
    const onPointerDown = (event: PointerEvent) => {
      if (!rootRef.current?.contains(event.target as Node)) setOpen(false)
    }
    document.addEventListener('pointerdown', onPointerDown)
    return () => document.removeEventListener('pointerdown', onPointerDown)
  }, [open])

  const close = () => {
    setOpen(false)
    triggerRef.current?.focus()
  }

  const choose = (action: TagAction) => {
    setOpen(false)
    onAction(action, tag)
  }

  const onMenuKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const items = Array.from(
      menuRef.current?.querySelectorAll<HTMLElement>('[role="menuitem"]') ?? [],
    )
    const index = items.indexOf(document.activeElement as HTMLElement)
    if (event.key === 'Escape') {
      event.preventDefault()
      event.stopPropagation()
      close()
    } else if (event.key === 'ArrowDown') {
      event.preventDefault()
      items[(index + 1) % items.length]?.focus()
    } else if (event.key === 'ArrowUp') {
      event.preventDefault()
      items[(index - 1 + items.length) % items.length]?.focus()
    } else if (event.key === 'Tab') {
      setOpen(false)
    }
  }

  let deleteHint: string
  if (tag.imageCount === 0) deleteHint = t('view.mergeHint', { count: 0 })
  else if (preview.data === undefined) deleteHint = t('view.deleteHintLoading')
  else if (preview.data.requeueCount === 0) deleteHint = t('view.deleteHintNone')
  else
    deleteHint = t('view.deleteHint', {
      count: preview.data.requeueCount,
      formatted: formatNumber(preview.data.requeueCount),
    })

  return (
    <div className="bw-tag-card__menu-root" ref={rootRef}>
      <button
        ref={triggerRef}
        type="button"
        className="bw-tag-card__more"
        aria-label={t('view.more', { name: tag.name })}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        onClick={() => setOpen((value) => !value)}
      >
        <MoreHorizontal size={16} aria-hidden="true" />
      </button>
      {open && (
        <div
          id={menuId}
          ref={menuRef}
          role="menu"
          aria-label={t('view.more', { name: tag.name })}
          className="bw-tag-menu"
          tabIndex={-1}
          onKeyDown={onMenuKeyDown}
        >
          <button type="button" role="menuitem" onClick={() => choose('rename')}>
            {t('view.rename')}
          </button>
          <button type="button" role="menuitem" onClick={() => choose('merge')}>
            {t(`categoryText.${tag.category}.merge`)}
            <span className="bw-tag-menu__hint">
              {t('view.mergeHint', {
                count: tag.imageCount,
                formatted: formatNumber(tag.imageCount),
              })}
            </span>
          </button>
          <button
            type="button"
            role="menuitem"
            className="bw-tag-menu__danger"
            onClick={() => choose('delete')}
          >
            {t('view.delete')}
            <span className="bw-tag-menu__hint">{deleteHint}</span>
          </button>
        </div>
      )}
    </div>
  )
}
