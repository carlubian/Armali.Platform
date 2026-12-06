import {
  keepPreviousData,
  useMutation,
  useQuery,
  useQueryClient,
} from '@tanstack/react-query'
import { Plus, Search } from 'lucide-react'
import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useNavigate, useParams, useSearchParams } from 'react-router-dom'

import { formatNumber } from '@/app/i18n/formatters'
import { NotFound } from '@/components/feedback/SystemScreens'
import { PageHeader } from '@/components/page/PageHeader'
import { Button, Input, Spinner, Tabs, Toast } from '@/components/ui'

import {
  categoryFromSlug,
  categorySlugs,
  fetchTagList,
  setTagStar,
  tagCategories,
  tagListQueryKey,
  type Tag,
  type TagCard as TagCardData,
  type TagCategory,
  type TagList,
  type TagSort,
} from './api'
import { TagCard, type TagAction } from './TagCard'
import {
  CreateTagDialog,
  DeleteTagDialog,
  MergeTagDialog,
  RenameTagDialog,
  type TagRef,
} from './TagDialogs'

import '@/components/page/Page.css'
import './TagsPage.css'

type DialogState =
  | { kind: 'create' }
  | { kind: 'rename'; tag: TagRef }
  | { kind: 'merge'; tag: TagRef; target?: Pick<Tag, 'id' | 'name'> }
  | { kind: 'delete'; tag: TagRef }

interface Notice {
  tone: 'success' | 'danger'
  text: string
}

const searchDebounceMs = 200
const otherLetter = '#'

const sectionId = (category: TagCategory, letter: string) =>
  `bw-tags-${categorySlugs[category]}-${letter === otherLetter ? 'other' : letter}`

/** `/tags/:category`: one category of the Tags view (REQUIREMENTS 8). */
export function TagsPage() {
  const { category: slug } = useParams()
  const category = categoryFromSlug(slug)
  if (category === null) return <NotFound />
  return <TagsView key={category} category={category} />
}

function TagsView({ category }: { category: TagCategory }) {
  const { t } = useTranslation('tags')
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [searchParams, setSearchParams] = useSearchParams()
  const query = searchParams.get('q') ?? ''
  const sort: TagSort = searchParams.get('sort') === 'stars' ? 'stars' : 'name'
  const [search, setSearch] = useState(query)
  const [dialog, setDialog] = useState<DialogState | null>(null)
  const [notice, setNotice] = useState<Notice | null>(null)
  const text = (key: string, options?: Record<string, unknown>) =>
    t(`categoryText.${category}.${key}`, options)

  // The search box writes to the URL after a short pause (replace, not push).
  useEffect(() => {
    if (search === query) return
    const timer = setTimeout(() => {
      setSearchParams(
        (params) => {
          const next = new URLSearchParams(params)
          if (search.trim() === '') next.delete('q')
          else next.set('q', search)
          return next
        },
        { replace: true },
      )
    }, searchDebounceMs)
    return () => clearTimeout(timer)
  }, [search, query, setSearchParams])

  const list = useQuery({
    queryKey: tagListQueryKey(category, query.trim(), sort),
    queryFn: ({ signal }) => fetchTagList(category, query.trim(), sort, signal),
    placeholderData: keepPreviousData,
  })
  const data = list.data

  const star = useMutation({
    mutationFn: (tag: TagCardData) => setTagStar(tag.id, !tag.starredToday),
    onSuccess: (state) => {
      // Patch in place: re-sorting "Most starred" under the pointer would be jarring.
      queryClient.setQueriesData<TagList>({ queryKey: ['tags', 'list'] }, (old) =>
        old === undefined
          ? old
          : {
              ...old,
              items: old.items.map((item) =>
                item.id === state.id
                  ? {
                      ...item,
                      starCount: state.starCount,
                      starredToday: state.starredToday,
                    }
                  : item,
              ),
            },
      )
      void queryClient.invalidateQueries({ queryKey: ['tags', 'search'] })
    },
    onError: () => setNotice({ tone: 'danger', text: t('view.starFailed') }),
  })

  const setSort = (value: string) =>
    setSearchParams(
      (params) => {
        const next = new URLSearchParams(params)
        if (value === 'stars') next.set('sort', 'stars')
        else next.delete('sort')
        return next
      },
      { replace: true },
    )

  const onAction = (action: TagAction, tag: TagCardData) =>
    setDialog({ kind: action, tag })
  const done = (message: string) => {
    setDialog(null)
    setNotice({ tone: 'success', text: message })
  }

  const categoryTabs = tagCategories.map((value) => ({
    value,
    label: t(`categories.${value}`),
    count: data?.categories[categorySlugs[value] as keyof TagList['categories']],
  }))

  return (
    <main className="bw-page bw-tags">
      <div className="bw-page__body">
        <PageHeader
          eyebrow={t('view.eyebrow')}
          title={text('title')}
          aside={
            <Button
              variant="outline"
              size="sm"
              iconLeft={<Plus size={16} aria-hidden="true" />}
              onClick={() => setDialog({ kind: 'create' })}
            >
              {text('new')}
            </Button>
          }
        />

        <div className="bw-tags__toolbar">
          <Tabs
            aria-label={t('view.categoriesLabel')}
            tabs={categoryTabs}
            value={category}
            onChange={(value) =>
              void navigate({
                pathname: `/tags/${categorySlugs[value as TagCategory]}`,
                search: sort === 'stars' ? '?sort=stars' : '',
              })
            }
          />
          <div className="bw-tags__controls">
            <Input
              className="bw-tags__search"
              type="search"
              placeholder={text('search')}
              aria-label={text('search').replace('…', '')}
              iconLeft={<Search size={16} aria-hidden="true" />}
              value={search}
              onChange={(event) => setSearch(event.target.value)}
            />
            <Tabs
              aria-label={t('view.sortLabel')}
              variant="line"
              tabs={[
                { value: 'name', label: t('view.sortName') },
                { value: 'stars', label: t('view.sortStars') },
              ]}
              value={sort}
              onChange={setSort}
            />
          </div>
        </div>

        {data === undefined ? (
          list.isError ? (
            <div className="bw-tags__state" role="alert">
              <p>{t('view.loadFailed')}</p>
              <Button variant="outline" size="sm" onClick={() => void list.refetch()}>
                {t('common.tryAgain', { ns: 'platform' })}
              </Button>
            </div>
          ) : (
            <div className="bw-tags__state">
              <Spinner size={28} label={t('common.loading', { ns: 'platform' })} />
            </div>
          )
        ) : data.items.length === 0 ? (
          <div className="bw-tags__state">
            {query.trim() === '' ? (
              <>
                <h2>{text('empty')}</h2>
                <p>{text('emptyBody')}</p>
              </>
            ) : (
              <h2>{text('noMatch', { query: query.trim() })}</h2>
            )}
          </div>
        ) : sort === 'stars' ? (
          <div className="bw-tags__grid">
            {data.items.map((tag) => (
              <TagCard
                key={tag.id}
                tag={tag}
                starPending={star.isPending && star.variables.id === tag.id}
                onToggleStar={(value) => star.mutate(value)}
                onAction={onAction}
              />
            ))}
          </div>
        ) : (
          <>
            <nav className="bw-tags__letters" aria-label={t('view.lettersLabel')}>
              {data.letters.map(({ letter, count }) => (
                <button
                  key={letter}
                  type="button"
                  className="bw-tags__letter"
                  disabled={count === 0}
                  aria-label={
                    letter === otherLetter
                      ? t('view.otherLetter')
                      : t('view.jumpTo', { letter })
                  }
                  onClick={() => {
                    const section = document.getElementById(sectionId(category, letter))
                    section?.scrollIntoView({ behavior: 'smooth', block: 'start' })
                    section?.focus({ preventScroll: true })
                  }}
                >
                  {letter}
                </button>
              ))}
            </nav>
            {data.letters
              .filter(({ count }) => count > 0)
              .map(({ letter, count }) => (
                <section
                  key={letter}
                  id={sectionId(category, letter)}
                  className="bw-tags__section"
                  tabIndex={-1}
                  aria-labelledby={`${sectionId(category, letter)}-title`}
                >
                  <div className="bw-tags__section-head">
                    <h2 id={`${sectionId(category, letter)}-title`}>{letter}</h2>
                    <span>
                      {text('count', { count, formatted: formatNumber(count) })}
                    </span>
                  </div>
                  <div className="bw-tags__grid">
                    {data.items
                      .filter((tag) => tag.initial === letter)
                      .map((tag) => (
                        <TagCard
                          key={tag.id}
                          tag={tag}
                          starPending={star.isPending && star.variables.id === tag.id}
                          onToggleStar={(value) => star.mutate(value)}
                          onAction={onAction}
                        />
                      ))}
                  </div>
                </section>
              ))}
          </>
        )}
      </div>

      {dialog?.kind === 'create' && (
        <CreateTagDialog
          category={category}
          onClose={() => setDialog(null)}
          onDone={done}
        />
      )}
      {dialog?.kind === 'rename' && (
        <RenameTagDialog
          tag={dialog.tag}
          onClose={() => setDialog(null)}
          onDone={done}
          onMergeInstead={(target) =>
            setDialog({ kind: 'merge', tag: dialog.tag, target })
          }
        />
      )}
      {dialog?.kind === 'merge' && (
        <MergeTagDialog
          tag={dialog.tag}
          initialTarget={dialog.target}
          onClose={() => setDialog(null)}
          onDone={done}
        />
      )}
      {dialog?.kind === 'delete' && (
        <DeleteTagDialog
          tag={dialog.tag}
          onClose={() => setDialog(null)}
          onDone={done}
          onMergeInstead={() => setDialog({ kind: 'merge', tag: dialog.tag })}
        />
      )}

      {notice !== null && (
        <div className="bw-toast-dock">
          <Toast
            tone={notice.tone}
            role={notice.tone === 'danger' ? 'alert' : 'status'}
            onClose={() => setNotice(null)}
            closeLabel={t('common.close', { ns: 'platform' })}
          >
            {notice.text}
          </Toast>
        </div>
      )}
    </main>
  )
}
