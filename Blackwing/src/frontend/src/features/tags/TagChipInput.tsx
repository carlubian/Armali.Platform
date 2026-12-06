import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Plus, RotateCcw, Star, X } from 'lucide-react'
import { useEffect, useId, useMemo, useState } from 'react'
import type { KeyboardEvent, ReactNode, Ref } from 'react'
import { useTranslation } from 'react-i18next'

import { isApiError } from '@/app/api/errors'
import { problemCode } from '@/app/api/problems'
import { formatNumber } from '@/app/i18n/formatters'

import {
  createTag,
  matchesTagQuery,
  maxTagNameLength,
  normalizeTagName,
  searchTags,
  tagSearchQueryKey,
  tidyTagName,
  type Tag,
  type TagCategory,
} from './api'

import './TagChipInput.css'

/** A tag used on a recently decided image, `imagesAgo` decisions back (1 = last one). */
export interface RecentTag {
  tag: Tag
  imagesAgo: number
}

export interface TagChipInputProps {
  id: string
  category: TagCategory
  label: string
  /** Shown beside the label, for example a keyboard hint. */
  labelAside?: ReactNode
  placeholder: string
  /** Selected tags of this category. */
  tags: readonly Tag[]
  pinnedIds?: ReadonlySet<string>
  recent?: readonly RecentTag[]
  onAdd: (tag: Tag) => void
  onRemove: (tag: Tag) => void
  inputRef?: Ref<HTMLInputElement>
  describedBy?: string
  /**
   * Where suggestions come from. Defaults to the category's tag search; the
   * gallery filters pass the facets that still match the current filter.
   * `queryKey` is the cache key prefix; the typed query is appended.
   */
  suggestions?: {
    queryKey: readonly unknown[]
    fetch: (query: string, signal?: AbortSignal) => Promise<Tag[]>
  }
  /** Offers "Create “x” in <Category>" (default). Filters only pick existing tags. */
  allowCreate?: boolean
  /** Shows the star total in suggestions and on chips (gallery filters). */
  showStars?: boolean
  /** A line above the suggestions, for example "Only tags that still match". */
  listHeader?: ReactNode
  /** Staged removals (viewer editing): struck through, with Restore. */
  removed?: readonly Tag[]
  onRestore?: (tag: Tag) => void
}

type Option =
  | { kind: 'tag'; tag: Tag; imagesAgo?: number }
  | { kind: 'create'; name: string }

const maxOptions = 8
const maxRecent = 3
const debounceMs = 150

function useDebounced(value: string, delay: number): string {
  const [debounced, setDebounced] = useState(value)
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delay)
    return () => clearTimeout(timer)
  }, [value, delay])
  return debounced
}

/** Bolds the part of `name` that matched the query (start of the name or of a word). */
function Highlighted({ name, query }: { name: string; query: string }) {
  const key = normalizeTagName(query)
  const normalized = normalizeTagName(name)
  let start = normalized.startsWith(key) ? 0 : normalized.indexOf(` ${key}`) + 1
  if (key === '' || start < 0 || normalized.length !== name.length) start = -1
  if (start < 0) return <span>{name}</span>
  return (
    <span>
      {name.slice(0, start)}
      <strong>{name.slice(start, start + key.length)}</strong>
      {name.slice(start + key.length)}
    </span>
  )
}

/**
 * Chips plus autocomplete for one tag category (REQUIREMENTS 5 and 9): prefix
 * suggestions (recently used first, then by stars and image count), inline
 * creation, ↑/↓ + Enter to choose, Esc to close, Backspace on empty to remove
 * the last chip. Ctrl/Alt shortcuts are left to the page.
 */
export function TagChipInput({
  id,
  category,
  label,
  labelAside,
  placeholder,
  tags,
  pinnedIds,
  recent = [],
  onAdd,
  onRemove,
  inputRef,
  describedBy,
  suggestions,
  allowCreate = true,
  showStars = false,
  listHeader,
  removed = [],
  onRestore,
}: TagChipInputProps) {
  const { t } = useTranslation('tags')
  const queryClient = useQueryClient()
  const listId = useId()
  const [text, setText] = useState('')
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(0)
  const [creating, setCreating] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const query = tidyTagName(text)
  const debounced = useDebounced(query, debounceMs)
  const search = useQuery({
    queryKey:
      suggestions === undefined
        ? tagSearchQueryKey(category, debounced)
        : [...suggestions.queryKey, debounced],
    queryFn: ({ signal }) =>
      suggestions === undefined
        ? searchTags(category, debounced, signal, maxOptions + 4)
        : suggestions.fetch(debounced, signal),
    enabled: open,
    staleTime: 10_000,
  })

  const options = useMemo<Option[]>(() => {
    const selected = new Set([...tags, ...removed].map((tag) => tag.id))
    const recentMatches = recent
      .filter(
        ({ tag }) =>
          tag.category === category &&
          !selected.has(tag.id) &&
          matchesTagQuery(tag.name, query),
      )
      .sort((a, b) => a.imagesAgo - b.imagesAgo)
      .slice(0, maxRecent)
    const shown = new Set(recentMatches.map(({ tag }) => tag.id))
    const fromServer = (search.data ?? []).filter(
      (tag) =>
        !selected.has(tag.id) && !shown.has(tag.id) && matchesTagQuery(tag.name, query),
    )
    const list: Option[] = [
      ...recentMatches.map(({ tag, imagesAgo }) => ({
        kind: 'tag' as const,
        tag,
        imagesAgo,
      })),
      ...fromServer.map((tag) => ({ kind: 'tag' as const, tag })),
    ].slice(0, maxOptions)

    const key = normalizeTagName(query)
    const exists =
      tags.some((tag) => normalizeTagName(tag.name) === key) ||
      list.some(
        (option) => option.kind === 'tag' && normalizeTagName(option.tag.name) === key,
      )
    if (allowCreate && key !== '' && !exists && query.length <= maxTagNameLength) {
      list.push({ kind: 'create', name: query })
    }
    return list
  }, [allowCreate, category, query, recent, removed, search.data, tags])

  const expanded = open && options.length > 0
  const activeIndex = Math.min(active, Math.max(options.length - 1, 0))

  function reset() {
    setText('')
    setActive(0)
    setError(null)
  }

  async function choose(option: Option) {
    if (option.kind === 'tag') {
      onAdd(option.tag)
      reset()
      return
    }

    setCreating(true)
    setError(null)
    try {
      const tag = await createTag(category, option.name)
      void queryClient.invalidateQueries({ queryKey: ['tags'] })
      onAdd(tag)
      reset()
    } catch (caught) {
      if (problemCode(caught) === 'tag.name_taken') {
        // Created meanwhile (another tab): use the existing one.
        const found = await searchTags(category, option.name).catch(() => [])
        const match = found.find(
          (tag) => normalizeTagName(tag.name) === normalizeTagName(option.name),
        )
        if (match !== undefined) {
          onAdd(match)
          reset()
          return
        }
      }
      setError(
        isApiError(caught) && caught.kind === 'validation'
          ? t('input.invalidName', { max: maxTagNameLength })
          : t('input.createFailed'),
      )
    } finally {
      setCreating(false)
    }
  }

  function handleKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (event.ctrlKey || event.altKey || event.metaKey) return

    switch (event.key) {
      case 'ArrowDown':
        event.preventDefault()
        if (!open) setOpen(true)
        else setActive((activeIndex + 1) % Math.max(options.length, 1))
        break
      case 'ArrowUp':
        event.preventDefault()
        setActive((activeIndex - 1 + options.length) % Math.max(options.length, 1))
        break
      case 'Enter': {
        const option = expanded ? options[activeIndex] : undefined
        if (option !== undefined) {
          event.preventDefault()
          if (!creating) void choose(option)
        }
        break
      }
      case 'Escape':
        if (expanded) {
          event.preventDefault()
          event.stopPropagation()
          setOpen(false)
        }
        break
      case 'Backspace': {
        const last = tags.at(-1)
        if (text === '' && last !== undefined) {
          event.preventDefault()
          onRemove(last)
        }
        break
      }
      default:
        break
    }
  }

  const optionId = (index: number) => `${listId}-option-${index}`

  return (
    <div className={`bw-tag-input bw-tag-input--${category.toLowerCase()}`}>
      <div className="bw-tag-input__label">
        <label htmlFor={id}>{label}</label>
        {labelAside}
      </div>
      <div className="bw-tag-input__field">
        {tags.map((tag) => {
          const pinned = pinnedIds?.has(tag.id) ?? false
          return (
            <span
              key={tag.id}
              className="bw-tag-chip"
              data-pinned={pinned || undefined}
            >
              {tag.name}
              {showStars && <StarCount count={tag.starCount} />}
              {pinned && (
                <span className="bw-tag-chip__pinned">{t('input.pinned')}</span>
              )}
              <button
                type="button"
                aria-label={t('input.remove', { name: tag.name })}
                // Tab goes from one category input to the next (REQUIREMENTS 9);
                // Backspace on the empty input removes chips from the keyboard.
                tabIndex={-1}
                onClick={() => onRemove(tag)}
              >
                <X size={14} aria-hidden="true" />
              </button>
            </span>
          )
        })}
        {removed.map((tag) => (
          <span key={tag.id} className="bw-tag-chip bw-tag-chip--removed">
            <s>{tag.name}</s>
            <button
              type="button"
              aria-label={t('input.restore', { name: tag.name })}
              tabIndex={-1}
              onClick={() => onRestore?.(tag)}
            >
              <RotateCcw size={13} aria-hidden="true" />
            </button>
          </span>
        ))}
        <input
          ref={inputRef}
          id={id}
          role="combobox"
          aria-autocomplete="list"
          aria-expanded={expanded}
          aria-controls={listId}
          aria-activedescendant={expanded ? optionId(activeIndex) : undefined}
          aria-describedby={describedBy}
          autoComplete="off"
          spellCheck={false}
          value={text}
          placeholder={
            tags.length === 0 && removed.length === 0 ? placeholder : undefined
          }
          maxLength={maxTagNameLength * 2}
          disabled={creating}
          onChange={(event) => {
            setText(event.target.value)
            setActive(0)
            setError(null)
            setOpen(event.target.value.trim() !== '')
          }}
          onKeyDown={handleKeyDown}
          onBlur={() => setOpen(false)}
        />
      </div>
      {error !== null && (
        <p className="bw-tag-input__error" role="alert">
          {error}
        </p>
      )}
      <ul
        id={listId}
        role="listbox"
        aria-label={t('input.suggestions', { category: label })}
        className="bw-tag-input__list"
        hidden={!expanded}
      >
        {expanded && listHeader != null && (
          <li role="presentation" className="bw-tag-input__list-header">
            {listHeader}
          </li>
        )}
        {expanded &&
          options.map((option, index) => (
            <li
              key={option.kind === 'tag' ? option.tag.id : 'create'}
              id={optionId(index)}
              role="option"
              aria-selected={index === activeIndex}
              className={
                option.kind === 'create'
                  ? 'bw-tag-option bw-tag-option--create'
                  : 'bw-tag-option'
              }
              // Keep focus in the input: choose on mouse down, before blur closes the list.
              onMouseDown={(event) => {
                event.preventDefault()
                void choose(option)
              }}
              onMouseEnter={() => setActive(index)}
            >
              {option.kind === 'tag' ? (
                <>
                  <Highlighted name={option.tag.name} query={query} />
                  {showStars && <StarCount count={option.tag.starCount} />}
                  <span className="bw-tag-option__meta">
                    {option.imagesAgo !== undefined
                      ? t('input.usedAgo', { count: option.imagesAgo })
                      : t('input.imageCount', {
                          count: option.tag.imageCount,
                          formatted: formatNumber(option.tag.imageCount),
                        })}
                  </span>
                </>
              ) : (
                <>
                  <Plus size={14} aria-hidden="true" />
                  {t('input.create', { name: option.name, category: label })}
                </>
              )}
            </li>
          ))}
      </ul>
    </div>
  )
}

/** Star total beside a tag name (gallery filters). */
function StarCount({ count }: { count: number }) {
  const { t } = useTranslation('tags')
  if (count === 0) return null
  return (
    <span className="bw-tag-stars" aria-label={t('input.stars', { count })}>
      <Star size={12} aria-hidden="true" fill="currentColor" />
      {formatNumber(count)}
    </span>
  )
}
