import { apiRequest } from '@/app/api/client'

export interface LauncherSummary {
  validatedImages: number
  pending: number
  processing: number
  failed: number
  possibleDuplicates: number
  tags: { people: number; places: number; topics: number }
}

export const launcherQueryKey = ['launcher'] as const

export function fetchLauncherSummary(signal?: AbortSignal): Promise<LauncherSummary> {
  return apiRequest<LauncherSummary>('/api/launcher', { signal })
}
