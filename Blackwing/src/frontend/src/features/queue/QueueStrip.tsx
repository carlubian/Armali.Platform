import { Check, X } from 'lucide-react'
import { useTranslation } from 'react-i18next'

import { Spinner } from '@/components/ui'
import { thumbnailUrl } from '@/features/upload/api'

import type { QueueImage } from './api'

export type Decision = 'validated' | 'rejected'

interface QueueStripProps {
  items: readonly QueueImage[]
  decisions: Readonly<Record<string, Decision>>
  currentIndex: number
  onSelect: (id: string) => void
}

const before = 3
const after = 12

/** A few decided images, the current one, and the next ones in arrival order. */
export function QueueStrip({
  items,
  decisions,
  currentIndex,
  onSelect,
}: QueueStripProps) {
  const { t } = useTranslation('queue')
  const start = Math.max(0, currentIndex - before)
  const visible = items.slice(start, currentIndex + after + 1)

  return (
    <ol className="bw-strip" aria-label={t('strip.label')}>
      {visible.map((item, offset) => {
        const index = start + offset
        const decision = decisions[item.id]
        const isCurrent = index === currentIndex
        const processing = item.status === 'Processing'
        const label = isCurrent
          ? t('strip.currentItem', { name: item.fileName })
          : processing
            ? t('strip.processing')
            : decision !== undefined
              ? t(`strip.${decision}`, { name: item.fileName })
              : t('strip.pending', { name: item.fileName })
        const selectable = !isCurrent && !processing && decision === undefined

        return (
          <li key={item.id}>
            <button
              type="button"
              className="bw-strip__item"
              data-current={isCurrent || undefined}
              data-decision={decision}
              aria-label={label}
              aria-current={isCurrent ? 'true' : undefined}
              disabled={!selectable}
              tabIndex={-1}
              onClick={() => onSelect(item.id)}
            >
              {processing ? (
                <Spinner size={18} label="" aria-hidden="true" />
              ) : (
                <img src={thumbnailUrl(item.id)} alt="" />
              )}
              {decision !== undefined && (
                <span className="bw-strip__mark" aria-hidden="true">
                  {decision === 'validated' ? <Check size={14} /> : <X size={14} />}
                </span>
              )}
            </button>
          </li>
        )
      })}
    </ol>
  )
}
