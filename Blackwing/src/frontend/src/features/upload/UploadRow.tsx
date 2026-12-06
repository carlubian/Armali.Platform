import { ImageIcon } from 'lucide-react'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'

import { Button } from '@/components/ui'

import { thumbnailUrl } from './api'
import { formatBytes } from './formatting'
import type { UploadItem } from './uploadManager'

const tone: Record<UploadItem['state'], 'muted' | 'active' | 'ok' | 'bad'> = {
  waiting: 'muted',
  uploading: 'active',
  processing: 'active',
  queued: 'ok',
  uploadFailed: 'bad',
  rejected: 'bad',
  processingFailed: 'bad',
}

function Thumbnail({ item }: { item: UploadItem }) {
  const [failed, setFailed] = useState(false)
  if (item.state === 'queued' && item.imageId !== undefined && !failed) {
    // Derivatives have EXIF orientation applied: a rotated photo shows upright.
    return (
      <img
        className="bw-upload-row__thumb"
        src={thumbnailUrl(item.imageId)}
        alt=""
        loading="lazy"
        onError={() => setFailed(true)}
      />
    )
  }
  return (
    <span
      className="bw-upload-row__thumb bw-upload-row__thumb--placeholder"
      aria-hidden="true"
    >
      <ImageIcon size={18} />
    </span>
  )
}

interface UploadRowProps {
  item: UploadItem
  onRetry: (key: string) => void
}

export function UploadRow({ item, onRetry }: UploadRowProps) {
  const { t } = useTranslation('upload')
  const reason =
    item.state === 'processingFailed'
      ? (item.failureReason ?? t('errors.processingUnknown'))
      : item.errorKey !== undefined
        ? t(`errors.${item.errorKey}`)
        : ''
  const percent = item.size === 0 ? 0 : Math.floor((item.loadedBytes / item.size) * 100)

  return (
    <li className="bw-upload-row">
      <Thumbnail item={item} />
      <span className="bw-upload-row__text">
        <span className="bw-upload-row__name">{item.name}</span>
        <span className="bw-upload-row__size">{formatBytes(item.size)}</span>
      </span>
      <span className="bw-upload-row__status" data-tone={tone[item.state]}>
        {t(`status.${item.state}`, { percent, reason })}
      </span>
      {item.state === 'uploadFailed' && (
        <Button
          variant="outline"
          size="sm"
          onClick={() => onRetry(item.key)}
          aria-label={t('retryFile', { name: item.name })}
        >
          {t('retry')}
        </Button>
      )}
    </li>
  )
}
