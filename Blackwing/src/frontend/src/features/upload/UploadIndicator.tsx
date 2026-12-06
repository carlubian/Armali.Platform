import { Upload } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'

import { formatNumber } from '@/app/i18n/formatters'
import { Spinner } from '@/components/ui'

import { useUploads } from './UploadManagerContext'

/** Top-bar progress shown on every screen while a batch is moving. */
export function UploadIndicator() {
  const { t } = useTranslation('upload')
  const uploads = useUploads()
  if (!uploads.isActive) return null

  const { counts } = uploads
  const label = uploads.isSending
    ? t('indicator.uploading', {
        done: formatNumber(counts.uploaded + counts.failed),
        total: formatNumber(counts.total),
      })
    : t('indicator.processing', { count: counts.processing })

  return (
    <Link
      className="bw-upload-indicator"
      to="/upload"
      aria-label={`${label}. ${t('indicator.open')}`}
    >
      {uploads.isSending ? (
        <Upload size={16} aria-hidden="true" />
      ) : (
        <Spinner size={16} label="" aria-hidden="true" />
      )}
      <span className="bw-upload-indicator__label">{label}</span>
      {uploads.isSending && (
        <span className="bw-upload-indicator__track" aria-hidden="true">
          <span
            className="bw-upload-indicator__bar"
            style={{ width: `${Math.round(uploads.progress * 100)}%` }}
          />
        </span>
      )}
    </Link>
  )
}
