import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Clock, KeyRound, Pencil, Trash2, UserPlus } from 'lucide-react'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'

import { accountsApi, accountsQueryKey, type Account } from '@/app/api/accounts'
import { formatDate } from '@/app/i18n/formatters'
import { sessionQueryKey, useSession } from '@/app/session/SessionContext'
import { PageHeader } from '@/components/page/PageHeader'
import { Avatar, Badge, Button, Spinner, Toast } from '@/components/ui'

import {
  CreateAccountDialog,
  DeleteAccountDialog,
  EditAccountDialog,
  ResetPasswordDialog,
} from './AccountDialogs'
import '@/components/page/Page.css'
import './AccountsPage.css'

type OpenDialog =
  | { kind: 'create' }
  | { kind: 'edit' | 'reset' | 'delete'; account: Account }
  | null

export function AccountsPage() {
  const { t, i18n } = useTranslation('accounts')
  const { t: tp } = useTranslation('platform')
  const { session } = useSession()
  const queryClient = useQueryClient()
  const [dialog, setDialog] = useState<OpenDialog>(null)
  const [notice, setNotice] = useState<string | null>(null)

  const accountsQuery = useQuery({
    queryKey: accountsQueryKey,
    queryFn: ({ signal }) => accountsApi.list(signal),
  })

  const close = () => setDialog(null)
  const done = (message: string) => {
    setDialog(null)
    setNotice(message)
    void queryClient.invalidateQueries({ queryKey: accountsQueryKey })
    // Renaming yourself changes the name shown in the top bar.
    void queryClient.invalidateQueries({ queryKey: sessionQueryKey })
  }

  const accounts = accountsQuery.data ?? []
  const adminCount = accounts.filter((account) => account.role === 'Admin').length

  return (
    <main className="bw-page armali-aurora">
      <div className="bw-page__body">
        <PageHeader
          eyebrow={t('eyebrow')}
          title={t('title')}
          description={t('description')}
          aside={
            <>
              <div className="bw-stat">
                <strong>{accounts.length}</strong>
                <span>{t('stats.accounts')}</span>
              </div>
              <div className="bw-stat">
                <strong>{adminCount}</strong>
                <span>{t('stats.admins')}</span>
              </div>
              <Button
                iconLeft={<UserPlus size={17} />}
                onClick={() => setDialog({ kind: 'create' })}
              >
                {t('newAccount')}
              </Button>
            </>
          }
        />

        {accountsQuery.isPending ? (
          <div className="bw-accounts__loading">
            <Spinner label={tp('common.loading')} />
          </div>
        ) : accountsQuery.isError ? (
          <div className="bw-alert" role="alert">
            {t('loadError')}{' '}
            <Button
              size="sm"
              variant="ghost"
              onClick={() => void accountsQuery.refetch()}
            >
              {tp('common.tryAgain')}
            </Button>
          </div>
        ) : (
          <ul className="bw-accounts" aria-label={t('title')}>
            {accounts.map((account) => {
              const isSelf = account.id === session?.userId
              return (
                <li key={account.id} className="bw-account">
                  <div className="bw-account__top">
                    <Avatar name={account.displayName} size="lg" />
                    <div className="bw-account__id">
                      <strong>{account.displayName}</strong>
                      <em>@{account.userName}</em>
                    </div>
                  </div>
                  <div className="bw-account__meta">
                    <Badge tone={account.role === 'Admin' ? 'azure' : 'neutral'}>
                      {t(`roles.${account.role}`)}
                    </Badge>
                    {isSelf && <Badge tone="aqua">{t('you')}</Badge>}
                  </div>
                  <div className="bw-account__joined">
                    <Clock size={14} aria-hidden="true" />
                    {t('joined', {
                      date: formatDate(account.createdAt, i18n.language),
                    })}
                  </div>
                  <div className="bw-account__actions">
                    <Button
                      size="sm"
                      variant="outline"
                      iconLeft={<Pencil size={15} />}
                      aria-label={`${t('actions.edit')} ${account.userName}`}
                      onClick={() => setDialog({ kind: 'edit', account })}
                    >
                      {t('actions.edit')}
                    </Button>
                    <Button
                      size="sm"
                      variant="outline"
                      iconLeft={<KeyRound size={15} />}
                      aria-label={`${t('actions.resetPassword')} ${account.userName}`}
                      onClick={() => setDialog({ kind: 'reset', account })}
                    >
                      {t('actions.resetPassword')}
                    </Button>
                    <Button
                      size="sm"
                      variant="ghost"
                      iconLeft={<Trash2 size={15} />}
                      aria-label={`${t('actions.delete')} ${account.userName}`}
                      disabled={isSelf}
                      title={isSelf ? t('actions.ownDeleteLocked') : undefined}
                      onClick={() => setDialog({ kind: 'delete', account })}
                    >
                      {t('actions.delete')}
                    </Button>
                  </div>
                </li>
              )
            })}
          </ul>
        )}
      </div>

      {dialog?.kind === 'create' && (
        <CreateAccountDialog onClose={close} onDone={done} />
      )}
      {dialog?.kind === 'edit' && (
        <EditAccountDialog
          account={dialog.account}
          isSelf={dialog.account.id === session?.userId}
          onClose={close}
          onDone={done}
        />
      )}
      {dialog?.kind === 'reset' && (
        <ResetPasswordDialog account={dialog.account} onClose={close} onDone={done} />
      )}
      {dialog?.kind === 'delete' && (
        <DeleteAccountDialog account={dialog.account} onClose={close} onDone={done} />
      )}

      {notice != null && (
        <div className="bw-toast-dock">
          <Toast
            tone="success"
            role="status"
            title={t('title')}
            onClose={() => setNotice(null)}
            closeLabel={tp('common.close')}
          >
            {notice}
          </Toast>
        </div>
      )}
    </main>
  )
}
