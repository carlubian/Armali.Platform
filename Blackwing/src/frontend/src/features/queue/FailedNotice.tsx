import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { TriangleAlert } from 'lucide-react'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'

import { formatNumber } from '@/app/i18n/formatters'
import { Button } from '@/components/ui'
import { formatBytes } from '@/features/upload/formatting'

import {
  discardAllFailedImages,
  discardFailedImage,
  failedImagesQueryKey,
  fetchFailedImages,
} from './api'

interface FailedNoticeProps {
  count: number
  onChanged: (remaining: number) => void
}

/**
 * Images whose processing failed stay out of the strip; this notice lists them
 * with their reason, and discarding is the only action (REQUIREMENTS 3.2).
 */
export function FailedNotice({ count, onChanged }: FailedNoticeProps) {
  const { t } = useTranslation('queue')
  const queryClient = useQueryClient()
  const [expanded, setExpanded] = useState(false)
  const failed = useQuery({
    queryKey: failedImagesQueryKey,
    queryFn: ({ signal }) => fetchFailedImages(signal),
    enabled: expanded,
  })

  const settle = async () => {
    const list = await queryClient.fetchQuery({
      queryKey: failedImagesQueryKey,
      queryFn: ({ signal }) => fetchFailedImages(signal),
    })
    void queryClient.invalidateQueries({ queryKey: ['launcher'] })
    void queryClient.invalidateQueries({ queryKey: ['images', 'upload-summary'] })
    onChanged(list.length)
    if (list.length === 0) setExpanded(false)
  }
  const discardOne = useMutation({ mutationFn: discardFailedImage, onSettled: settle })
  const discardAll = useMutation({
    mutationFn: discardAllFailedImages,
    onSettled: settle,
  })
  const busy = discardOne.isPending || discardAll.isPending

  if (count === 0) return null

  return (
    <section className="bw-failed" aria-labelledby="bw-failed-title">
      <div className="bw-failed__head">
        <TriangleAlert size={16} aria-hidden="true" />
        <span id="bw-failed-title">
          {t('failed.title', { count, formatted: formatNumber(count) })}
        </span>
        <Button
          variant="ghost"
          size="sm"
          aria-expanded={expanded}
          aria-controls="bw-failed-list"
          onClick={() => setExpanded((value) => !value)}
        >
          {expanded ? t('failed.hide') : t('failed.show')}
        </Button>
        <Button
          variant="outline"
          size="sm"
          disabled={busy}
          onClick={() => discardAll.mutate()}
        >
          {t('failed.discardAll')}
        </Button>
      </div>
      {(discardOne.isError || discardAll.isError) && (
        <p className="bw-failed__error" role="alert">
          {t('failed.discardFailed')}
        </p>
      )}
      {expanded && (
        <ul id="bw-failed-list" className="bw-failed__list">
          {(failed.data ?? []).map((image) => (
            <li key={image.id}>
              <span className="bw-failed__name">{image.fileName}</span>
              <span className="bw-failed__reason">
                {image.failureReason ?? t('failed.unknownReason')} ·{' '}
                {formatBytes(image.sizeBytes)}
              </span>
              <Button
                variant="ghost"
                size="sm"
                disabled={busy}
                aria-label={t('failed.discardFile', { name: image.fileName })}
                onClick={() => discardOne.mutate(image.id)}
              >
                {t('failed.discard')}
              </Button>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
