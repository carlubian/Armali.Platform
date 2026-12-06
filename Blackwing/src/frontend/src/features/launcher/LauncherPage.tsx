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

import { householdHour } from '@/app/i18n/formatters'
import { useSession } from '@/app/session/SessionContext'
import { PageHeader } from '@/components/page/PageHeader'
import { Badge } from '@/components/ui'

import '@/components/page/Page.css'
import './LauncherPage.css'

type TileKey = 'gallery' | 'people' | 'places' | 'topics' | 'upload' | 'queue'

interface TileDefinition {
  key: TileKey
  icon: LucideIcon
  tone: 'terracotta' | 'aqua' | 'azure' | 'sea' | 'sand' | 'gold'
  meta?: string
  /** Route of an area that is available; areas without one are still to come. */
  to?: string
}

// Areas land phase by phase; until then a tile is shown but inert.
const tiles: TileDefinition[] = [
  { key: 'gallery', icon: Images, tone: 'terracotta' },
  { key: 'people', icon: UserRound, tone: 'aqua' },
  { key: 'places', icon: MapPin, tone: 'azure' },
  { key: 'topics', icon: Hash, tone: 'sea' },
  {
    key: 'upload',
    icon: Upload,
    tone: 'sand',
    meta: 'tiles.upload.meta',
    to: '/upload',
  },
  { key: 'queue', icon: ListChecks, tone: 'gold' },
]

function greetingKey(hour: number): 'morning' | 'afternoon' | 'evening' {
  if (hour >= 5 && hour < 13) return 'morning'
  if (hour >= 13 && hour < 21) return 'afternoon'
  return 'evening'
}

export function LauncherPage() {
  const { t } = useTranslation('launcher')
  const { session } = useSession()
  const name = session?.displayName ?? ''

  return (
    <main className="bw-page armali-aurora">
      <div className="bw-page__body">
        <PageHeader
          eyebrow={t(`greeting.${greetingKey(householdHour())}`, { name })}
          title={t('title')}
          description={t('description')}
        />

        <ul className="bw-tiles" aria-label={t('sections')}>
          {tiles.map(({ key, icon: Icon, tone, meta, to }) => {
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
                  <span className="bw-tile__meta">{meta != null ? t(meta) : null}</span>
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
