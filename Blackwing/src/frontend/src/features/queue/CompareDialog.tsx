import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'

import { formatDate, formatDateTime } from '@/app/i18n/formatters'
import { Button, Dialog, Spinner } from '@/components/ui'
import { formatBytes } from '@/features/upload/formatting'

import { fetchImage, previewUrl, type QueueImage } from './api'

interface CompareDialogProps {
  image: QueueImage
  onClose: () => void
  onDiscard: () => void
}

function Side({ image, heading }: { image: QueueImage; heading: string }) {
  const { t } = useTranslation('queue')
  const details = [
    image.capturedAt !== null
      ? t('meta.captured', { date: formatDateTime(image.capturedAt) })
      : t('meta.noCapture'),
    image.width !== null && image.height !== null
      ? t('meta.dimensions', { width: image.width, height: image.height })
      : null,
    formatBytes(image.sizeBytes),
  ].filter((value) => value !== null)

  return (
    <figure className="bw-compare__side">
      <figcaption>
        <span className="armali-eyebrow">{heading}</span>
        <strong>{image.fileName}</strong>
      </figcaption>
      <div className="bw-compare__frame">
        <img src={previewUrl(image.id)} alt={image.fileName} />
      </div>
      <ul className="bw-compare__meta">
        {details.map((detail) => (
          <li key={detail}>{detail}</li>
        ))}
        <li>
          {image.validatedAt !== null
            ? t('compare.validatedOn', { date: formatDate(image.validatedAt) })
            : t('compare.uploadedOn', { date: formatDate(image.uploadedAt) })}
        </li>
        <li>
          {image.tags.length > 0
            ? image.tags.map((tag) => tag.name).join(' · ')
            : t('compare.noTags')}
        </li>
      </ul>
    </figure>
  )
}

/** Side-by-side view of a queue image and the other copy with the same bytes. */
export function CompareDialog({ image, onClose, onDiscard }: CompareDialogProps) {
  const { t } = useTranslation('queue')
  const otherId = image.duplicate?.imageId
  const other = useQuery({
    queryKey: ['images', 'detail', otherId],
    queryFn: ({ signal }) => fetchImage(otherId ?? '', signal),
    enabled: otherId !== undefined,
  })

  return (
    <Dialog
      open
      title={t('compare.title')}
      description={t('compare.description')}
      onClose={onClose}
      closeLabel={t('common.close', { ns: 'platform' })}
      width={1100}
      scrollable
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t('compare.keep')}
          </Button>
          <Button variant="danger" onClick={onDiscard}>
            {t('compare.discard')}
          </Button>
        </>
      }
    >
      <div className="bw-compare">
        <Side image={image} heading={t('compare.thisImage')} />
        {other.data !== undefined ? (
          <Side
            image={other.data}
            heading={
              other.data.status === 'Validated'
                ? t('compare.otherGallery')
                : t('compare.otherQueue')
            }
          />
        ) : other.isError ? (
          <p className="bw-compare__error">{t('compare.loadFailed')}</p>
        ) : (
          <div className="bw-compare__loading">
            <Spinner size={28} />
          </div>
        )}
      </div>
    </Dialog>
  )
}
