import { apiRequest } from '@/app/api/client'
import type { QueueImage } from '@/features/queue/api'
import type { Tag, TagCategory } from '@/features/tags/api'

export type GallerySort = 'newest' | 'oldest'

/** The gallery address state (REQUIREMENTS 6): filter tags, order, open image. */
export interface GalleryState {
  /** Filter tag ids in the order they were added. */
  tagIds: string[]
  sort: GallerySort
  /** Image open in the viewer, if any. */
  imageId: string | null
}

export interface GalleryImage {
  id: string
  width: number | null
  height: number | null
  effectiveAt: string
  /** "yyyy-MM" of the effective date in Europe/Madrid. */
  month: string
}

export interface GalleryPage {
  items: GalleryImage[]
  nextCursor: string | null
}

export interface GalleryMonth {
  year: number
  month: number
  count: number
}

export interface GallerySummary {
  total: number
  /** Newest first. */
  months: GalleryMonth[]
  /** The filter tags that exist; unknown ids are left out. */
  tags: Tag[]
}

export interface GalleryPosition {
  id: string
  inFilter: boolean
  /** 1-based; null when the image no longer matches the filter. */
  position: number | null
  total: number
  previousId: string | null
  nextId: string | null
}

/** A tag of the viewed image, with today's star. */
export interface ImageTag extends Tag {
  starredToday: boolean
}

export interface GalleryImageDetail extends Omit<QueueImage, 'tags'> {
  tags: ImageTag[]
}

export const galleryPageSize = 120

/** "2025-08" for a month group. */
export const monthKey = (year: number, month: number) =>
  `${year}-${String(month).padStart(2, '0')}`

function filterParams(tagIds: readonly string[]): URLSearchParams {
  const params = new URLSearchParams()
  for (const id of tagIds) params.append('tag', id)
  return params
}

export function fetchGalleryPage(
  tagIds: readonly string[],
  sort: GallerySort,
  cursor: string | null,
  signal?: AbortSignal,
): Promise<GalleryPage> {
  const params = filterParams(tagIds)
  params.set('sort', sort)
  params.set('limit', String(galleryPageSize))
  if (cursor !== null) params.set('cursor', cursor)
  return apiRequest<GalleryPage>(`/api/images/gallery?${params.toString()}`, { signal })
}

export function fetchGallerySummary(
  tagIds: readonly string[],
  signal?: AbortSignal,
): Promise<GallerySummary> {
  const params = filterParams(tagIds)
  return apiRequest<GallerySummary>(
    `/api/images/gallery/summary?${params.toString()}`,
    {
      signal,
    },
  )
}

export function fetchGalleryFacets(
  tagIds: readonly string[],
  category: TagCategory,
  query: string,
  signal?: AbortSignal,
  limit = 8,
): Promise<Tag[]> {
  const params = filterParams(tagIds)
  params.set('category', category)
  params.set('q', query)
  params.set('limit', String(limit))
  return apiRequest<Tag[]>(`/api/images/gallery/facets?${params.toString()}`, {
    signal,
  })
}

export function fetchGalleryPosition(
  imageId: string,
  tagIds: readonly string[],
  sort: GallerySort,
  signal?: AbortSignal,
): Promise<GalleryPosition> {
  const params = filterParams(tagIds)
  params.set('sort', sort)
  return apiRequest<GalleryPosition>(
    `/api/images/${encodeURIComponent(imageId)}/position?${params.toString()}`,
    { signal },
  )
}

export function fetchGalleryImage(
  id: string,
  signal?: AbortSignal,
): Promise<GalleryImageDetail> {
  return apiRequest<GalleryImageDetail>(`/api/images/${encodeURIComponent(id)}`, {
    signal,
  })
}

export function replaceImageTags(
  id: string,
  tagIds: readonly string[],
): Promise<GalleryImageDetail> {
  return apiRequest<GalleryImageDetail>(`/api/images/${encodeURIComponent(id)}/tags`, {
    method: 'PUT',
    body: JSON.stringify({ tagIds }),
  })
}

export function deleteImage(id: string): Promise<void> {
  return apiRequest<void>(`/api/images/${encodeURIComponent(id)}`, { method: 'DELETE' })
}

export function originalUrl(id: string): string {
  return `/api/images/${encodeURIComponent(id)}/original`
}

/** Everything that depends on the gallery contents, for invalidation. */
export const galleryRootKey = ['gallery'] as const
export const galleryPagesKey = (tagIds: readonly string[], sort: GallerySort) =>
  ['gallery', 'pages', [...tagIds].sort(), sort] as const
export const gallerySummaryKey = (tagIds: readonly string[]) =>
  ['gallery', 'summary', [...tagIds].sort()] as const
export const galleryFacetsKey = (tagIds: readonly string[], category: TagCategory) =>
  ['gallery', 'facets', [...tagIds].sort(), category] as const
export const galleryPositionKey = (
  imageId: string,
  tagIds: readonly string[],
  sort: GallerySort,
) => ['gallery', 'position', imageId, [...tagIds].sort(), sort] as const
export const galleryImageKey = (id: string) => ['gallery', 'image', id] as const

// ---------------------------------------------------------------------------
// Address

/** Reads the gallery state from `?tag=…&tag=…&sort=oldest&image=…`. */
export function readGalleryState(params: URLSearchParams): GalleryState {
  const tagIds = [...new Set(params.getAll('tag').filter((id) => id !== ''))]
  return {
    tagIds,
    sort: params.get('sort') === 'oldest' ? 'oldest' : 'newest',
    imageId: params.get('image') || null,
  }
}

/** The search string for a gallery state; the defaults are left out. */
export function gallerySearch(state: GalleryState): string {
  const params = new URLSearchParams()
  for (const id of state.tagIds) params.append('tag', id)
  if (state.sort === 'oldest') params.set('sort', 'oldest')
  if (state.imageId !== null) params.set('image', state.imageId)
  const text = params.toString()
  return text === '' ? '' : `?${text}`
}

/** Link to the gallery filtered by one tag (tag cards, viewer chips). */
export function galleryLink(tagIds: readonly string[], sort: GallerySort = 'newest') {
  return `/gallery${gallerySearch({ tagIds: [...tagIds], sort, imageId: null })}`
}
