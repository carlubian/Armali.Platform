import type { TFunction } from 'i18next'

import { formatNumber } from '@/app/i18n/formatters'

/** `3.8 MB`, `420 KB`: one decimal for megabytes, none below. */
export function formatBytes(bytes: number): string {
  if (bytes >= 1024 * 1024) {
    return `${formatNumber(Math.round((bytes / (1024 * 1024)) * 10) / 10)} MB`
  }
  return `${formatNumber(Math.max(1, Math.round(bytes / 1024)))} KB`
}

/** Rounded, human time left: seconds below a minute, then minutes, then hours. */
export function formatDuration(seconds: number, t: TFunction<'upload'>): string {
  if (seconds < 60)
    return t('time.seconds', { count: Math.max(1, Math.ceil(seconds / 5) * 5) })
  const minutes = Math.round(seconds / 60)
  if (minutes < 60) return t('time.minutes', { count: minutes })
  return t('time.hours', { count: Math.round(minutes / 60) })
}
