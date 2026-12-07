import { useMutation, useQueryClient } from '@tanstack/react-query'
import { CircleAlert } from 'lucide-react'
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'

import { Button } from '@/components/ui'
import {
  createNewTags,
  tagCategories,
  type Tag,
  type TagCategory,
} from '@/features/tags/api'
import { TagChipInput } from '@/features/tags/TagChipInput'

import { replaceImageTags, type GalleryImageDetail } from './api'

interface ViewerTagEditorProps {
  image: GalleryImageDetail
  onCancel: () => void
  onSaved: (image: GalleryImageDetail) => void
}

function Kbd({ children }: { children: string }) {
  return <kbd className="bw-kbd">{children}</kbd>
}

/**
 * Viewer tag editing (REQUIREMENTS 7.1): three category inputs with
 * autocomplete and inline creation, as in the queue. Changes are staged —
 * removed tags stay visible with Restore and a line sums up what will change —
 * and nothing reaches the server until Save tags (Ctrl+Enter), not even the
 * tags typed as new: they are created on save. Esc cancels. At least one tag
 * must remain.
 */
export function ViewerTagEditor({ image, onCancel, onSaved }: ViewerTagEditorProps) {
  const { t } = useTranslation('gallery')
  const queryClient = useQueryClient()
  const [added, setAdded] = useState<Tag[]>([])
  const [removedIds, setRemovedIds] = useState<ReadonlySet<string>>(new Set())
  const [blocked, setBlocked] = useState(false)
  const inputRefs = useRef<Record<TagCategory, HTMLInputElement | null>>({
    People: null,
    Places: null,
    Topics: null,
  })

  const original = image.tags
  const kept = useMemo(
    () => original.filter((tag) => !removedIds.has(tag.id)),
    [original, removedIds],
  )
  const removed = useMemo(
    () => original.filter((tag) => removedIds.has(tag.id)),
    [original, removedIds],
  )
  const final = useMemo<Tag[]>(() => [...kept, ...added], [added, kept])

  useEffect(() => {
    inputRefs.current.People?.focus()
  }, [])

  const add = (tag: Tag) => {
    setBlocked(false)
    if (original.some((entry) => entry.id === tag.id)) {
      setRemovedIds((ids) => new Set([...ids].filter((id) => id !== tag.id)))
    } else if (!added.some((entry) => entry.id === tag.id)) {
      setAdded([...added, tag])
    }
  }
  const remove = (tag: Tag) => {
    if (added.some((entry) => entry.id === tag.id)) {
      setAdded(added.filter((entry) => entry.id !== tag.id))
    } else {
      setRemovedIds((ids) => new Set([...ids, tag.id]))
    }
  }
  const restore = (tag: Tag) => {
    setBlocked(false)
    setRemovedIds((ids) => new Set([...ids].filter((id) => id !== tag.id)))
  }

  const save = useMutation({
    mutationFn: async (tags: Tag[]) => {
      const { tags: final, created } = await createNewTags(tags)
      if (Object.keys(created).length > 0) {
        void queryClient.invalidateQueries({ queryKey: ['tags'] })
      }
      return replaceImageTags(
        image.id,
        final.map((tag) => tag.id),
      )
    },
    onSuccess: onSaved,
  })

  const changed = added.length > 0 || removed.length > 0
  const submit = useCallback(() => {
    if (save.isPending) return
    if (final.length === 0) {
      setBlocked(true)
      inputRefs.current.People?.focus()
      return
    }
    if (!changed) {
      onCancel()
      return
    }
    save.mutate(final)
  }, [changed, final, onCancel, save])

  // Ctrl+Enter saves and Esc cancels, from the inputs too. An open suggestion
  // list takes Esc first (the input marks the event as handled).
  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (event.defaultPrevented) return
      if ((event.ctrlKey || event.metaKey) && event.key === 'Enter') {
        event.preventDefault()
        submit()
      } else if (event.key === 'Escape' && !event.ctrlKey && !event.altKey) {
        event.preventDefault()
        onCancel()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [onCancel, submit])

  const parts: string[] = []
  if (removed.length > 0) parts.push(t('edit.removed', { count: removed.length }))
  if (added.length > 0) parts.push(t('edit.added', { count: added.length }))
  const summary = [
    parts.length === 0 ? t('edit.summaryNone') : parts.join(', '),
    t('edit.nothingSaved'),
    t('edit.keepOne'),
  ].join(' · ')

  return (
    <section className="bw-viewer__edit" aria-label={t('edit.label')}>
      <div className="bw-viewer__edit-inputs">
        {tagCategories.map((category) => (
          <TagChipInput
            key={category}
            id={`viewer-${category.toLowerCase()}`}
            category={category}
            label={t(`categories.${category}`, { ns: 'tags' })}
            placeholder={t('edit.placeholder')}
            tags={final.filter((tag) => tag.category === category)}
            removed={removed.filter((tag) => tag.category === category)}
            onAdd={add}
            onRemove={remove}
            onRestore={restore}
            inputRef={(element) => {
              inputRefs.current[category] = element
            }}
            describedBy={
              category === 'People' && blocked ? 'bw-viewer-blocked' : undefined
            }
          />
        ))}
      </div>
      {blocked && (
        <p id="bw-viewer-blocked" className="bw-viewer__blocked" role="alert">
          <CircleAlert size={16} aria-hidden="true" />
          {t('edit.needOne')}
        </p>
      )}
      {save.isError && (
        <p className="bw-alert" role="alert">
          {t('edit.saveFailed')}
        </p>
      )}
      <div className="bw-viewer__edit-bar">
        <span className="bw-viewer__edit-summary" aria-live="polite">
          {summary}
        </span>
        <div className="bw-viewer__edit-actions">
          <Button variant="ghost" size="sm" onClick={onCancel}>
            {t('edit.cancel')} <Kbd>Esc</Kbd>
          </Button>
          <Button
            size="sm"
            disabled={save.isPending || final.length === 0}
            onClick={submit}
          >
            {save.isPending ? t('edit.saving') : t('edit.save')} <Kbd>Ctrl+Enter</Kbd>
          </Button>
        </div>
      </div>
    </section>
  )
}
