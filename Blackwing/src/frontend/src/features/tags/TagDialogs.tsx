import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Search } from 'lucide-react'
import { useEffect, useMemo, useState } from 'react'
import { useForm } from 'react-hook-form'
import { useTranslation } from 'react-i18next'
import { z } from 'zod'

import { isApiError } from '@/app/api/errors'
import { problemCode } from '@/app/api/problems'
import { formatNumber } from '@/app/i18n/formatters'
import { Button, Dialog, Input, Spinner } from '@/components/ui'
import { thumbnailUrl } from '@/features/upload/api'

import {
  createTag,
  deleteTag,
  fetchTagDeletionPreview,
  maxTagNameLength,
  mergeTag,
  renameTag,
  searchTags,
  tagDeletionQueryKey,
  tidyTagName,
  type Tag,
  type TagCategory,
} from './api'

/** A tag as the dialogs need it. */
export interface TagRef {
  id: string
  category: TagCategory
  name: string
  imageCount: number
}

interface DialogBaseProps {
  onClose: () => void
  /** Called after a successful change with the confirmation to show. */
  onDone: (message: string) => void
}

/** Refreshes everything a tag change can affect: lists, suggestions, counts, the queue. */
function useInvalidateAfterChange() {
  const queryClient = useQueryClient()
  return (requeued: boolean) => {
    void queryClient.invalidateQueries({ queryKey: ['tags'] })
    void queryClient.invalidateQueries({ queryKey: ['launcher'] })
    if (requeued) void queryClient.invalidateQueries({ queryKey: ['images'] })
  }
}

function useNameSchema() {
  const { t } = useTranslation('tags')
  return useMemo(
    () =>
      z.object({
        name: z
          .string()
          .transform(tidyTagName)
          .pipe(
            z
              .string()
              .min(1, t('dialogs.nameRequired'))
              .max(
                maxTagNameLength,
                t('dialogs.nameTooLong', { max: maxTagNameLength }),
              ),
          ),
      }),
    [t],
  )
}

interface NameTakenProblem {
  existingTagId?: string
  existingTagName?: string
}

function nameTaken(error: unknown): NameTakenProblem | null {
  if (problemCode(error) !== 'tag.name_taken' || !isApiError(error)) return null
  return (error.problem ?? {}) as NameTakenProblem
}

export function CreateTagDialog({
  category,
  onClose,
  onDone,
}: DialogBaseProps & { category: TagCategory }) {
  const { t } = useTranslation('tags')
  const schema = useNameSchema()
  const invalidate = useInvalidateAfterChange()
  type Values = z.input<typeof schema>
  const form = useForm<Values, unknown, z.output<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: { name: '' },
  })
  const mutation = useMutation({
    mutationFn: ({ name }: { name: string }) => createTag(category, name),
    onSuccess: (tag) => {
      invalidate(false)
      onDone(t('dialogs.create.done', { name: tag.name }))
    },
  })

  const taken = nameTaken(mutation.error)
  const nameError =
    form.formState.errors.name?.message ??
    (taken !== null
      ? t('dialogs.nameTaken', {
          name: taken.existingTagName ?? form.getValues('name'),
          category: t(`categories.${category}`),
        })
      : undefined)

  return (
    <Dialog
      open
      title={t('dialogs.create.title', { label: t(`categoryText.${category}.new`) })}
      onClose={onClose}
      closeLabel={t('common.close', { ns: 'platform' })}
      width={480}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t('dialogs.cancel')}
          </Button>
          <Button type="submit" form="bw-create-tag" disabled={mutation.isPending}>
            {mutation.isPending
              ? t('dialogs.create.submitting')
              : t('dialogs.create.submit')}
          </Button>
        </>
      }
    >
      <form
        id="bw-create-tag"
        className="bw-tag-dialog"
        noValidate
        onSubmit={(event) =>
          void form.handleSubmit((values) => mutation.mutate(values))(event)
        }
      >
        {mutation.isError && taken === null && (
          <div className="bw-alert" role="alert">
            {t('dialogs.failed')}
          </div>
        )}
        <Input
          label={t('dialogs.name')}
          hint={t('dialogs.nameHint', { max: maxTagNameLength })}
          autoComplete="off"
          // The dialog opens on purpose to type a name.
          // eslint-disable-next-line jsx-a11y/no-autofocus
          autoFocus
          error={nameError}
          {...form.register('name')}
        />
      </form>
    </Dialog>
  )
}

export function RenameTagDialog({
  tag,
  onClose,
  onDone,
  onMergeInstead,
}: DialogBaseProps & {
  tag: TagRef
  /** Offered when the new name belongs to another tag of the category. */
  onMergeInstead: (target: Pick<Tag, 'id' | 'name'>) => void
}) {
  const { t } = useTranslation('tags')
  const schema = useNameSchema()
  const invalidate = useInvalidateAfterChange()
  type Values = z.input<typeof schema>
  const form = useForm<Values, unknown, z.output<typeof schema>>({
    resolver: zodResolver(schema),
    defaultValues: { name: tag.name },
  })
  const mutation = useMutation({
    mutationFn: ({ name }: { name: string }) => renameTag(tag.id, name),
    onSuccess: (renamed) => {
      invalidate(false)
      onDone(t('dialogs.rename.done', { name: renamed.name }))
    },
  })

  const taken = nameTaken(mutation.error)
  const nameError =
    form.formState.errors.name?.message ??
    (taken !== null
      ? t('dialogs.nameTaken', {
          name: taken.existingTagName ?? form.getValues('name'),
          category: t(`categories.${tag.category}`),
        })
      : undefined)

  return (
    <Dialog
      open
      title={t('dialogs.rename.title', { name: tag.name })}
      onClose={onClose}
      closeLabel={t('common.close', { ns: 'platform' })}
      width={480}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t('dialogs.cancel')}
          </Button>
          <Button type="submit" form="bw-rename-tag" disabled={mutation.isPending}>
            {mutation.isPending
              ? t('dialogs.rename.submitting')
              : t('dialogs.rename.submit')}
          </Button>
        </>
      }
    >
      <form
        id="bw-rename-tag"
        className="bw-tag-dialog"
        noValidate
        onSubmit={(event) =>
          void form.handleSubmit((values) => mutation.mutate(values))(event)
        }
      >
        {mutation.isError && taken === null && (
          <div className="bw-alert" role="alert">
            {t('dialogs.failed')}
          </div>
        )}
        <Input
          label={t('dialogs.name')}
          hint={t('dialogs.nameHint', { max: maxTagNameLength })}
          autoComplete="off"
          // The dialog opens on purpose to edit the name.
          // eslint-disable-next-line jsx-a11y/no-autofocus
          autoFocus
          error={nameError}
          {...form.register('name')}
        />
        {taken?.existingTagId != null && (
          <div>
            <Button
              variant="outline"
              size="sm"
              onClick={() =>
                onMergeInstead({
                  id: taken.existingTagId ?? '',
                  name: taken.existingTagName ?? '',
                })
              }
            >
              {t('dialogs.rename.mergeInstead', { name: taken.existingTagName })}
            </Button>
          </div>
        )}
      </form>
    </Dialog>
  )
}

function useDebounced(value: string, delay: number): string {
  const [debounced, setDebounced] = useState(value)
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delay)
    return () => clearTimeout(timer)
  }, [value, delay])
  return debounced
}

export function MergeTagDialog({
  tag,
  initialTarget,
  onClose,
  onDone,
}: DialogBaseProps & { tag: TagRef; initialTarget?: Pick<Tag, 'id' | 'name'> }) {
  const { t } = useTranslation('tags')
  const invalidate = useInvalidateAfterChange()
  const [query, setQuery] = useState('')
  const [target, setTarget] = useState<Pick<Tag, 'id' | 'name'> | null>(
    initialTarget ?? null,
  )
  const debounced = useDebounced(query, 150)
  const categoryName = t(`categories.${tag.category}`)

  const candidates = useQuery({
    queryKey: ['tags', 'search', tag.category, debounced, 'merge'],
    queryFn: ({ signal }) => searchTags(tag.category, debounced, signal, 20),
    staleTime: 10_000,
  })
  const options = (candidates.data ?? []).filter((candidate) => candidate.id !== tag.id)

  const mutation = useMutation({
    mutationFn: (targetId: string) => mergeTag(tag.id, targetId),
    onSuccess: (merged) => {
      invalidate(true)
      onDone(t('dialogs.merge.done', { source: tag.name, target: merged.name }))
    },
  })

  return (
    <Dialog
      open
      title={t('dialogs.merge.title', { name: tag.name })}
      description={t('dialogs.merge.body', {
        count: tag.imageCount,
        formatted: formatNumber(tag.imageCount),
        name: tag.name,
      })}
      onClose={onClose}
      closeLabel={t('common.close', { ns: 'platform' })}
      width={520}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t('dialogs.cancel')}
          </Button>
          <Button
            disabled={target === null || mutation.isPending}
            onClick={() => target !== null && mutation.mutate(target.id)}
          >
            {mutation.isPending
              ? t('dialogs.merge.submitting')
              : t('dialogs.merge.submit')}
          </Button>
        </>
      }
    >
      <div className="bw-tag-dialog">
        {mutation.isError && (
          <div className="bw-alert" role="alert">
            {t('dialogs.failed')}
          </div>
        )}
        <Input
          label={t('dialogs.merge.target')}
          placeholder={t('dialogs.merge.targetPlaceholder', { category: categoryName })}
          autoComplete="off"
          iconLeft={<Search size={16} aria-hidden="true" />}
          value={query}
          onChange={(event) => setQuery(event.target.value)}
          // The target search is the first thing to do here.
          // eslint-disable-next-line jsx-a11y/no-autofocus
          autoFocus={initialTarget === undefined}
        />
        <ul className="bw-merge-targets" aria-label={t('dialogs.merge.targetsLabel')}>
          {options.map((option) => (
            <li key={option.id}>
              <button
                type="button"
                className="bw-merge-target"
                aria-pressed={target?.id === option.id}
                onClick={() => setTarget({ id: option.id, name: option.name })}
              >
                <span className="bw-merge-target__name">{option.name}</span>
                <span className="bw-merge-target__count">
                  {t('view.imageCount', {
                    count: option.imageCount,
                    formatted: formatNumber(option.imageCount),
                  })}
                </span>
              </button>
            </li>
          ))}
        </ul>
        {candidates.isSuccess && options.length === 0 && (
          <p className="bw-tag-dialog__note">{t('dialogs.merge.noTargets')}</p>
        )}
        {target !== null && (
          <p className="bw-tag-dialog__note" role="status">
            {t('dialogs.merge.chosen', { name: target.name })}
          </p>
        )}
      </div>
    </Dialog>
  )
}

export function DeleteTagDialog({
  tag,
  onClose,
  onDone,
  onMergeInstead,
}: DialogBaseProps & { tag: TagRef; onMergeInstead: () => void }) {
  const { t } = useTranslation('tags')
  const invalidate = useInvalidateAfterChange()
  const preview = useQuery({
    queryKey: tagDeletionQueryKey(tag.id),
    queryFn: ({ signal }) => fetchTagDeletionPreview(tag.id, signal),
  })
  const mutation = useMutation({
    mutationFn: () => deleteTag(tag.id),
    onSuccess: ({ requeued }) => {
      invalidate(requeued > 0)
      onDone(
        requeued > 0
          ? t('dialogs.delete.doneRequeued', {
              count: requeued,
              formatted: formatNumber(requeued),
              name: tag.name,
            })
          : t('dialogs.delete.done', { name: tag.name }),
      )
    },
  })

  const data = preview.data
  const hiddenCount =
    data === undefined ? 0 : data.requeueCount - data.requeuePreviewIds.length

  return (
    <Dialog
      open
      role="alertdialog"
      title={t('dialogs.delete.title', { name: tag.name })}
      onClose={onClose}
      closeLabel={t('common.close', { ns: 'platform' })}
      width={560}
      footer={
        <div className="bw-tag-dialog__footer">
          <Button variant="ghost" onClick={onClose}>
            {t('dialogs.cancel')}
          </Button>
          <div className="bw-tag-dialog__footer-actions">
            <Button variant="outline" onClick={onMergeInstead}>
              {t('dialogs.delete.mergeInstead')}
            </Button>
            <Button
              variant="danger"
              disabled={data === undefined || mutation.isPending}
              onClick={() => mutation.mutate()}
            >
              {mutation.isPending
                ? t('dialogs.delete.submitting')
                : t('dialogs.delete.submit')}
            </Button>
          </div>
        </div>
      }
    >
      <div className="bw-tag-dialog bw-tag-delete">
        {(mutation.isError || preview.isError) && (
          <div className="bw-alert" role="alert">
            {t('dialogs.failed')}
          </div>
        )}
        {data === undefined ? (
          preview.isPending && (
            <div className="bw-tag-delete__loading">
              <Spinner size={20} label={t('dialogs.delete.loading')} />
            </div>
          )
        ) : (
          <>
            <p>
              {t('dialogs.delete.summary', {
                name: data.name,
                images: t('dialogs.delete.images', {
                  count: data.imageCount,
                  formatted: formatNumber(data.imageCount),
                }),
                stars: t('dialogs.delete.stars', {
                  count: data.starCount,
                  formatted: formatNumber(data.starCount),
                }),
              })}
            </p>
            {data.imageCount > 0 && (
              <div className="bw-tag-delete__stats">
                <div className="bw-tag-delete__stat bw-tag-delete__stat--stay">
                  <strong>{formatNumber(data.stayCount)}</strong>
                  <span>{t('dialogs.delete.stay')}</span>
                </div>
                <div className="bw-tag-delete__stat bw-tag-delete__stat--requeue">
                  <strong>{formatNumber(data.requeueCount)}</strong>
                  <span>{t('dialogs.delete.requeue')}</span>
                </div>
              </div>
            )}
            {data.requeuePreviewIds.length > 0 && (
              <div className="bw-tag-delete__thumbs">
                {data.requeuePreviewIds.map((id) => (
                  <img key={id} src={thumbnailUrl(id)} alt="" />
                ))}
                {hiddenCount > 0 && (
                  <span className="bw-tag-delete__more">
                    {t('dialogs.delete.moreImages', {
                      formatted: formatNumber(hiddenCount),
                    })}
                  </span>
                )}
                <span className="bw-tag-dialog__note">
                  {t('dialogs.delete.requeueNote')}
                </span>
              </div>
            )}
            {data.imageCount > 0 && (
              <p className="bw-tag-dialog__note">
                {t('dialogs.delete.mergeHint', {
                  count: data.imageCount,
                  formatted: formatNumber(data.imageCount),
                })}
              </p>
            )}
          </>
        )}
      </div>
    </Dialog>
  )
}
