import { useQuery } from '@tanstack/react-query'
import { useEffect, useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'

import { formatNumber } from '@/app/i18n/formatters'
import { Button, Spinner, Toast } from '@/components/ui'

import { fetchUploadSummary, maxBatchFiles, uploadSummaryQueryKey } from './api'
import { formatDuration } from './formatting'
import { UploadDropzone } from './UploadDropzone'
import { useUploadManager, useUploads } from './UploadManagerContext'
import type { UploadItem, UploadSnapshot } from './uploadManager'
import { UploadRow } from './UploadRow'

import '@/components/page/Page.css'
import './UploadPage.css'

// Rows that need attention first, then the ones moving, then the finished ones.
const order: Record<UploadItem['state'], number> = {
  uploadFailed: 0,
  processingFailed: 1,
  rejected: 2,
  uploading: 3,
  waiting: 4,
  processing: 5,
  queued: 6,
}

function BatchHeader({ uploads }: { uploads: UploadSnapshot }) {
  const { t } = useTranslation('upload')
  const { counts } = uploads
  const done = counts.uploaded + counts.failed

  let title: string
  let detail: string
  if (uploads.isSending) {
    title = t('batch.uploading', {
      done: formatNumber(done),
      total: formatNumber(counts.total),
    })
    detail =
      uploads.etaSeconds === null
        ? t('batch.etaUnknown')
        : t('batch.eta', { time: formatDuration(uploads.etaSeconds, t) })
  } else if (counts.processing > 0) {
    title = t('batch.processing', { count: counts.processing })
    detail = t('batch.keepWorking')
  } else {
    title = t('batch.done')
    detail = ''
  }

  return (
    <div className="bw-batch__head">
      <div className="bw-batch__title-row">
        <div className="bw-batch__title">
          {uploads.isActive && <Spinner size={20} label={title} />}
          <h2>{title}</h2>
        </div>
        {detail !== '' && <span className="bw-batch__detail">{detail}</span>}
      </div>
      <div
        className="bw-progress"
        role="progressbar"
        aria-label={title}
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuenow={Math.round(uploads.progress * 100)}
      >
        <div
          className="bw-progress__bar"
          style={{ width: `${uploads.progress * 100}%` }}
        />
      </div>
    </div>
  )
}

function ReadyPanel({ uploads }: { uploads: UploadSnapshot }) {
  const { t } = useTranslation('upload')
  const summary = useQuery({
    queryKey: uploadSummaryQueryKey,
    queryFn: ({ signal }) => fetchUploadSummary(signal),
    refetchInterval: uploads.isActive ? 3_000 : false,
  })
  // Refresh as soon as an item of this batch changes state.
  const finished = uploads.counts.queued + uploads.counts.failed
  const { refetch } = summary
  useEffect(() => {
    if (finished > 0) void refetch()
  }, [finished, refetch])

  const data = summary.data
  const fromBatch = uploads.counts.queued
  const earlier = data === undefined ? 0 : Math.max(0, data.pending - fromBatch)

  return (
    <section className="bw-ready" aria-labelledby="bw-ready-title">
      <div id="bw-ready-title" className="armali-eyebrow">
        {t('ready.eyebrow')}
      </div>
      {data === undefined ? (
        summary.isError ? (
          <p className="bw-ready__body">{t('ready.unavailable')}</p>
        ) : (
          <Spinner size={28} />
        )
      ) : (
        <>
          <div className="bw-ready__count">{formatNumber(data.pending)}</div>
          <p className="bw-ready__body">
            {fromBatch > 0
              ? t('ready.body', {
                  batch: formatNumber(fromBatch),
                  earlier: formatNumber(earlier),
                })
              : t('ready.bodyIdle')}
          </p>
          {(data.processing > 0 || data.failed > 0) && (
            <ul className="bw-ready__notes">
              {data.processing > 0 && (
                <li>{t('ready.processing', { count: data.processing })}</li>
              )}
              {data.failed > 0 && <li>{t('ready.failed', { count: data.failed })}</li>}
            </ul>
          )}
        </>
      )}
      <Button variant="secondary" block disabled aria-describedby="bw-ready-soon">
        {t('ready.start')}
      </Button>
      <p id="bw-ready-soon" className="bw-ready__hint">
        {t('ready.startSoon')}
      </p>
    </section>
  )
}

export function UploadPage() {
  const { t } = useTranslation('upload')
  const manager = useUploadManager()
  const uploads = useUploads()
  const [overflow, setOverflow] = useState(0)

  const rows = useMemo(
    () => [...uploads.items].sort((a, b) => order[a.state] - order[b.state]),
    [uploads.items],
  )
  const { counts } = uploads
  const retryable = uploads.items.some((item) => item.state === 'uploadFailed')
  const clearable = uploads.items.some(
    (item) => !['waiting', 'uploading', 'processing'].includes(item.state),
  )

  return (
    <main className="bw-page">
      <div className="bw-page__body bw-upload">
        <div className="bw-page__header">
          <div className="bw-page__heading">
            <div className="armali-eyebrow">{t('eyebrow')}</div>
            <h1>{t('title')}</h1>
          </div>
        </div>

        <div className="bw-upload__layout">
          <div className="bw-upload__main">
            <UploadDropzone
              onFiles={(files) => setOverflow(manager.add(files).overflow)}
            />
            {overflow > 0 && (
              <Toast
                tone="gold"
                role="alert"
                onClose={() => setOverflow(0)}
                closeLabel={t('common.close', { ns: 'platform' })}
              >
                {t('dropzone.overflow', { count: overflow, max: maxBatchFiles })}
              </Toast>
            )}

            <section className="bw-batch" aria-label={t('batch.label')}>
              {counts.total === 0 ? (
                <p className="bw-batch__empty">{t('batch.empty')}</p>
              ) : (
                <>
                  <BatchHeader uploads={uploads} />
                  <ul className="bw-batch__rows" aria-label={t('batch.label')}>
                    {rows.map((item) => (
                      <UploadRow
                        key={item.key}
                        item={item}
                        onRetry={(key) => manager.retry(key)}
                      />
                    ))}
                  </ul>
                  <div className="bw-batch__foot">
                    <span>
                      {t('batch.summary', {
                        uploaded: formatNumber(counts.uploaded),
                        failed: formatNumber(counts.failed),
                        waiting: formatNumber(counts.waiting + counts.uploading),
                        total: formatNumber(counts.total),
                      })}
                    </span>
                    <span className="bw-batch__actions">
                      {retryable && (
                        <Button
                          variant="outline"
                          size="sm"
                          onClick={() => manager.retryAllFailed()}
                        >
                          {t('batch.retryAll')}
                        </Button>
                      )}
                      {clearable && (
                        <Button
                          variant="ghost"
                          size="sm"
                          onClick={() => manager.clearFinished()}
                        >
                          {t('batch.clear')}
                        </Button>
                      )}
                    </span>
                  </div>
                </>
              )}
            </section>
          </div>

          <aside className="bw-upload__aside">
            <ReadyPanel uploads={uploads} />
            <section className="bw-tips" aria-labelledby="bw-tips-title">
              <h2 id="bw-tips-title">{t('tips.title')}</h2>
              <p>{t('tips.progress')}</p>
              <p>{t('tips.duplicates')}</p>
              <p>{t('tips.order')}</p>
              <p>{t('tips.leaving')}</p>
            </section>
          </aside>
        </div>
      </div>
    </main>
  )
}
