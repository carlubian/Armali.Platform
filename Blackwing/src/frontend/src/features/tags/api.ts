import { apiRequest } from '@/app/api/client'

export type TagCategory = 'People' | 'Places' | 'Topics'

export const tagCategories: readonly TagCategory[] = ['People', 'Places', 'Topics']

export interface Tag {
  id: string
  category: TagCategory
  name: string
  /** Validated images carrying the tag. */
  imageCount: number
  starCount: number
}

export const maxTagNameLength = 64

export function searchTags(
  category: TagCategory,
  query: string,
  signal?: AbortSignal,
  limit = 8,
): Promise<Tag[]> {
  const params = new URLSearchParams({ category, q: query, limit: String(limit) })
  return apiRequest<Tag[]>(`/api/tags/search?${params.toString()}`, { signal })
}

export function createTag(category: TagCategory, name: string): Promise<Tag> {
  return apiRequest<Tag>('/api/tags', {
    method: 'POST',
    body: JSON.stringify({ category, name }),
  })
}

export const tagSearchQueryKey = (category: TagCategory, query: string) =>
  ['tags', 'search', category, query] as const

/** Display form: trimmed, internal whitespace runs collapsed (server rule). */
export function tidyTagName(value: string): string {
  return value.trim().replace(/\s+/g, ' ')
}

/** Comparison key matching the server: lower-case, accents stripped. */
export function normalizeTagName(value: string): string {
  return tidyTagName(value)
    .normalize('NFD')
    .replace(/\p{Mn}/gu, '')
    .normalize('NFC')
    .toLowerCase()
}

/** True when the tag name or one of its words starts with the query. */
export function matchesTagQuery(name: string, query: string): boolean {
  const key = normalizeTagName(query)
  if (key === '') return true
  const normalized = normalizeTagName(name)
  return normalized.startsWith(key) || normalized.includes(` ${key}`)
}
