import { useQuery } from '@tanstack/react-query'
import {
  Hash,
  Images,
  ListChecks,
  MapPin,
  Upload,
  UserRound,
  type LucideIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'

import { formatNumber, householdHour } from '@/app/i18n/formatters'
import { useSession } from '@/app/session/SessionContext'
import { PageHeader } from '@/components/page/PageHeader'
import { Badge } from '@/components/ui'

import { fetchLauncherSummary, launcherQueryKey, type LauncherSummary } from './api'

import '@/components/page/Page.css'
import './LauncherPage.css'

type TileKey = 'gallery' | 'people' | 'places' | 'topics' | 'upload' | 'queue'

interface TileDefinition {
  key: TileKey
  icon: LucideIcon
  tone: 'terracotta' | 'aqua' | 'azure' | 'sea' | 'sand' | 'gold'
  /** Route of an area that is available; areas without one are still to come. */
  to?: string
}

// Areas land phase by phase; until then a tile is shown but inert.
const tiles: TileDefinition[] = [
  { key: 'gallery', icon: Images, tone: 'terracotta', to: '/gallery' },
  { key: 'people', icon: UserRound, tone: 'aqua', to: '/tags/people' },
  { key: 'places', icon: MapPin, tone: 'azure', to: '/tags/places' },
  { key: 'topics', icon: Hash, tone: 'sea', to: '/tags/topics' },
  { key: 'upload', icon: Upload, tone: 'sand', to: '/upload' },
  { key: 'queue', icon: ListChecks, tone: 'gold', to: '/queue' },
]

type Translate = ReturnType<typeof useTranslation<'launcher'>>['t']

function tileMeta(key: TileKey, summary: LauncherSummary | undefined, t: Translate) {
  if (key === 'upload') return t('tiles.upload.meta')
  if (summary === undefined) return null
  switch (key) {
    case 'gallery':
      return t('meta.images', {
        count: summary.validatedImages,
        formatted: formatNumber(summary.validatedImages),
      })
    case 'people':
    case 'places':
    case 'topics':
      return t('meta.tags', {
        count: summary.tags[key],
        formatted: formatNumber(summary.tags[key]),
      })
    case 'queue': {
      const waiting = summary.pending + summary.processing
      const pending = t('meta.pending', { formatted: formatNumber(waiting) })
      return summary.possibleDuplicates > 0
        ? `${pending} · ${t('meta.duplicates', {
            count: summary.possibleDuplicates,
            formatted: formatNumber(summary.possibleDuplicates),
          })}`
        : pending
    }
  }
}

function greetingKey(hour: number): 'morning' | 'afternoon' | 'evening' {
  if (hour >= 5 && hour < 13) return 'morning'
  if (hour >= 13 && hour < 21) return 'afternoon'
  return 'evening'
}

export function LauncherPage() {
  const { t } = useTranslation('launcher')
  const { session } = useSession()
  const name = session?.displayName ?? ''
  const summary = useQuery({
    queryKey: launcherQueryKey,
    queryFn: ({ signal }) => fetchLauncherSummary(signal),
  }).data
  const waiting = summary === undefined ? 0 : summary.pending + summary.processing

  return (
    <main className="bw-page armali-aurora">
      <div className="bw-page__body">
        <PageHeader
          eyebrow={t(`greeting.${greetingKey(householdHour())}`, { name })}
          title={t('title')}
          description={
            summary === undefined
              ? t('description')
              : t('descriptionCount', {
                  count: summary.validatedImages,
                  formatted: formatNumber(summary.validatedImages),
                })
          }
          aside={
            waiting > 0 ? (
              <Link className="bw-launcher__badge" to="/queue">
                <Badge tone="gold" dot pulse>
                  {t('waiting', { count: waiting, formatted: formatNumber(waiting) })}
                </Badge>
              </Link>
            ) : undefined
          }
        />

        <ul className="bw-tiles" aria-label={t('sections')}>
          {tiles.map(({ key, icon: Icon, tone, to }) => {
            const meta = tileMeta(key, summary, t)
            const content = (
              <>
                <span
                  className={`bw-tile__icon bw-tile__icon--${tone}`}
                  aria-hidden="true"
                >
                  <Icon size={26} />
                </span>
                <h2 className="bw-tile__title">{t(`tiles.${key}.title`)}</h2>
                <p className="bw-tile__description">{t(`tiles.${key}.description`)}</p>
                <div className="bw-tile__foot">
                  <span className="bw-tile__meta">{meta}</span>
                  {to === undefined ? (
                    <Badge tone="neutral">{t('comingSoon')}</Badge>
                  ) : (
                    <span className="armali-eyebrow bw-tile__open" aria-hidden="true">
                      {t('open')}
                    </span>
                  )}
                </div>
              </>
            )
            return to === undefined ? (
              <li key={key} className="bw-tile" data-state="coming-soon">
                {content}
              </li>
            ) : (
              <li key={key} className="bw-tile-item">
                <Link className="bw-tile bw-tile--link" to={to}>
                  {content}
                </Link>
              </li>
            )
          })}
        </ul>
      </div>
    </main>
  )
}
