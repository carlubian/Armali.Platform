import {
  apiRequest,
  getCsrfToken,
  parseProblemText,
  SESSION_EXPIRED_EVENT,
} from '@/app/api/client'
import { ApiError, classifyStatus } from '@/app/api/errors'

export type ImageStatus = 'Processing' | 'Pending' | 'Validated' | 'Rejected' | 'Failed'

export interface UploadAccepted {
  id: string
  status: ImageStatus
  fileName: string
  sizeBytes: number
}

export interface ImageStatusInfo {
  id: string
  status: ImageStatus
  failureReason: string | null
  width: number | null
  height: number | null
}

export interface UploadSummary {
  processing: number
  pending: number
  failed: number
}

/** Largest file the server accepts (REQUIREMENTS 4). */
export const maxUploadBytes = 50 * 1024 * 1024
/** Most files added in one go. */
export const maxBatchFiles = 200
/** The status endpoint takes up to this many ids per request. */
export const maxStatusIds = 200
export const acceptedTypes = ['image/jpeg', 'image/png', 'image/webp'] as const
export const acceptedExtensions = ['.jpg', '.jpeg', '.png', '.webp'] as const

export interface UploadRequest {
  file: File
  onProgress: (loadedBytes: number) => void
  signal: AbortSignal
}

/**
 * Sends one file as the raw request body. `XMLHttpRequest` (not `fetch`) because
 * only it reports upload progress. Rejects with an `ApiError`; an abort rejects
 * with an `AbortError` `DOMException`.
 */
export async function uploadImage({
  file,
  onProgress,
  signal,
}: UploadRequest): Promise<UploadAccepted> {
  const token = await getCsrfToken(signal)

  return new Promise<UploadAccepted>((resolve, reject) => {
    const xhr = new XMLHttpRequest()
    const abort = () => xhr.abort()
    signal.addEventListener('abort', abort, { once: true })
    const finish = () => signal.removeEventListener('abort', abort)

    xhr.open('POST', '/api/images/uploads')
    xhr.withCredentials = true
    xhr.setRequestHeader('X-CSRF-TOKEN', token)
    xhr.setRequestHeader('X-File-Name', encodeURIComponent(file.name))
    xhr.setRequestHeader('Content-Type', 'application/octet-stream')
    xhr.upload.onprogress = (event) => onProgress(event.loaded)
    xhr.onload = () => {
      finish()
      if (xhr.status === 202) {
        resolve(JSON.parse(xhr.responseText) as UploadAccepted)
        return
      }
      const error = new ApiError(
        classifyStatus(xhr.status),
        xhr.status,
        parseProblemText(xhr.responseText),
      )
      if (error.kind === 'authentication-expired') {
        window.dispatchEvent(new Event(SESSION_EXPIRED_EVENT))
      }
      reject(error)
    }
    xhr.onerror = () => {
      finish()
      reject(new ApiError('unavailable', null))
    }
    xhr.onabort = () => {
      finish()
      reject(new DOMException('The upload was cancelled.', 'AbortError'))
    }
    xhr.send(file)
  })
}

export function fetchImageStatuses(
  ids: readonly string[],
  signal?: AbortSignal,
): Promise<ImageStatusInfo[]> {
  const query = ids.map((id) => `id=${encodeURIComponent(id)}`).join('&')
  return apiRequest<ImageStatusInfo[]>(`/api/images/status?${query}`, { signal })
}

export function fetchUploadSummary(signal?: AbortSignal): Promise<UploadSummary> {
  return apiRequest<UploadSummary>('/api/images/summary', { signal })
}

export function thumbnailUrl(imageId: string): string {
  return `/api/images/${encodeURIComponent(imageId)}/thumb`
}

export const uploadSummaryQueryKey = ['images', 'upload-summary'] as const
