import { apiRequest } from '@/app/api/client'
import type { Tag } from '@/features/tags/api'
import type { ImageStatus } from '@/features/upload/api'

export interface DuplicateInfo {
  imageId: string
  status: ImageStatus
  validatedAt: string | null
}

export interface QueueImage {
  id: string
  status: ImageStatus
  fileName: string
  contentType: string
  sizeBytes: number
  width: number | null
  height: number | null
  capturedAt: string | null
  uploadedAt: string
  validatedAt: string | null
  queueSeq: number
  duplicate: DuplicateInfo | null
  tags: Tag[]
}

export interface QueuePage {
  items: QueueImage[]
  nextCursor: number | null
  /** Images still to decide (processing or pending). */
  remaining: number
  failed: number
}

export interface FailedImage {
  id: string
  fileName: string
  sizeBytes: number
  failureReason: string | null
  uploadedAt: string
}

export const queuePageSize = 50

export function fetchQueuePage(
  after: number | null,
  signal?: AbortSignal,
  limit = queuePageSize,
): Promise<QueuePage> {
  const params = new URLSearchParams({ limit: String(limit) })
  if (after !== null) params.set('after', String(after))
  return apiRequest<QueuePage>(`/api/images/queue?${params.toString()}`, { signal })
}

export function fetchImage(id: string, signal?: AbortSignal): Promise<QueueImage> {
  return apiRequest<QueueImage>(`/api/images/${encodeURIComponent(id)}`, { signal })
}

export function fetchFailedImages(signal?: AbortSignal): Promise<FailedImage[]> {
  return apiRequest<FailedImage[]>('/api/images/failed', { signal })
}

export function validateImage(id: string, tagIds: readonly string[]): Promise<void> {
  return apiRequest<void>(`/api/images/${encodeURIComponent(id)}/validate`, {
    method: 'POST',
    body: JSON.stringify({ tagIds }),
  })
}

export function rejectImage(id: string): Promise<void> {
  return apiRequest<void>(`/api/images/${encodeURIComponent(id)}/reject`, {
    method: 'POST',
  })
}

export function restoreImage(id: string): Promise<void> {
  return apiRequest<void>(`/api/images/${encodeURIComponent(id)}/restore`, {
    method: 'POST',
  })
}

export function discardFailedImage(id: string): Promise<void> {
  return apiRequest<void>(`/api/images/${encodeURIComponent(id)}`, { method: 'DELETE' })
}

export function discardAllFailedImages(): Promise<void> {
  return apiRequest<void>('/api/images/failed', { method: 'DELETE' })
}

export function previewUrl(imageId: string): string {
  return `/api/images/${encodeURIComponent(imageId)}/preview`
}

export const failedImagesQueryKey = ['images', 'failed'] as const
