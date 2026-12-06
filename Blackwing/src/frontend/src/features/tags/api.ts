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

// ---------------------------------------------------------------------------
// Tags view (REQUIREMENTS 8)

export type TagSort = 'name' | 'stars'

/** URL segment of each category in `/tags/:category`. */
export const categorySlugs: Record<TagCategory, string> = {
  People: 'people',
  Places: 'places',
  Topics: 'topics',
}

export function categoryFromSlug(slug: string | undefined): TagCategory | null {
  return tagCategories.find((category) => categorySlugs[category] === slug) ?? null
}

export interface TagCard extends Tag {
  /** "A"–"Z", or "#" for names that do not start with a letter. */
  initial: string
  starredToday: boolean
  /** Most recent validated image of the tag, if any. */
  coverImageId: string | null
}

export interface TagLetter {
  letter: string
  count: number
}

export interface TagList {
  items: TagCard[]
  /** A–Z then "#", with the number of tags in the current result. */
  letters: TagLetter[]
  categories: { people: number; places: number; topics: number }
}

export interface TagStarState {
  id: string
  starCount: number
  starredToday: boolean
}

export interface TagDeletionPreview {
  id: string
  category: TagCategory
  name: string
  imageCount: number
  starCount: number
  /** Images that keep another tag and stay in the gallery. */
  stayCount: number
  /** Images left without tags, which go back to the queue. */
  requeueCount: number
  requeuePreviewIds: string[]
}

export const tagListQueryKey = (category: TagCategory, query: string, sort: TagSort) =>
  ['tags', 'list', category, query, sort] as const

export const tagDeletionQueryKey = (id: string) => ['tags', 'deletion', id] as const

export function fetchTagList(
  category: TagCategory,
  query: string,
  sort: TagSort,
  signal?: AbortSignal,
): Promise<TagList> {
  const params = new URLSearchParams({ category, sort })
  if (query !== '') params.set('q', query)
  return apiRequest<TagList>(`/api/tags?${params.toString()}`, { signal })
}

const tagPath = (id: string) => `/api/tags/${encodeURIComponent(id)}`

export function renameTag(id: string, name: string): Promise<Tag> {
  return apiRequest<Tag>(tagPath(id), {
    method: 'PATCH',
    body: JSON.stringify({ name }),
  })
}

export function mergeTag(sourceId: string, targetTagId: string): Promise<Tag> {
  return apiRequest<Tag>(`${tagPath(sourceId)}/merge`, {
    method: 'POST',
    body: JSON.stringify({ targetTagId }),
  })
}

export function fetchTagDeletionPreview(
  id: string,
  signal?: AbortSignal,
): Promise<TagDeletionPreview> {
  return apiRequest<TagDeletionPreview>(`${tagPath(id)}/deletion`, { signal })
}

export function deleteTag(id: string): Promise<{ requeued: number }> {
  return apiRequest<{ requeued: number }>(tagPath(id), { method: 'DELETE' })
}

export function setTagStar(id: string, starred: boolean): Promise<TagStarState> {
  return apiRequest<TagStarState>(`${tagPath(id)}/star`, {
    method: starred ? 'PUT' : 'DELETE',
  })
}
