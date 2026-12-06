import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { KeyRound } from 'lucide-react'
import { useMemo, useState } from 'react'
import { useForm } from 'react-hook-form'
import { useTranslation } from 'react-i18next'
import { z } from 'zod'

import { hasFieldProblem } from '@/app/api/problems'
import { sessionApi } from '@/app/api/session'
import { useSession } from '@/app/session/SessionContext'
import { PageHeader } from '@/components/page/PageHeader'
import { Avatar, Button, Card, Input, Toast } from '@/components/ui'

import '@/components/page/Page.css'
import './ProfilePage.css'

const minimumPasswordLength = 12

export function ProfilePage() {
  const { t } = useTranslation('profile')
  const { t: tp } = useTranslation('platform')
  const { session } = useSession()
  const [changed, setChanged] = useState(false)

  const schema = useMemo(
    () =>
      z
        .object({
          currentPassword: z.string().min(1, t('password.currentRequired')),
          newPassword: z.string().min(minimumPasswordLength, t('password.newTooShort')),
          confirmPassword: z.string(),
        })
        .refine((values) => values.newPassword === values.confirmPassword, {
          path: ['confirmPassword'],
          message: t('password.mismatch'),
        }),
    [t],
  )
  type PasswordValues = z.infer<typeof schema>

  const form = useForm<PasswordValues>({
    resolver: zodResolver(schema),
    defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' },
  })
  const { errors } = form.formState

  const mutation = useMutation({
    mutationFn: (values: PasswordValues) =>
      sessionApi.changePassword({
        currentPassword: values.currentPassword,
        newPassword: values.newPassword,
      }),
    onMutate: () => setChanged(false),
    onSuccess: () => {
      form.reset()
      setChanged(true)
    },
  })

  if (session === null) return null

  const currentError =
    errors.currentPassword?.message ??
    (hasFieldProblem(mutation.error, 'currentPassword')
      ? t('password.currentIncorrect')
      : undefined)
  const newError =
    errors.newPassword?.message ??
    (hasFieldProblem(mutation.error, 'newPassword')
      ? t('password.newRejected')
      : undefined)
  const genericError =
    mutation.isError && currentError === undefined && newError === undefined

  return (
    <main className="bw-page armali-aurora">
      <div className="bw-page__body bw-profile">
        <PageHeader
          eyebrow={t('eyebrow')}
          title={t('title')}
          description={t('description')}
        />

        <div className="bw-profile__grid">
          <Card title={t('details.title')} subtitle={t('details.hint')}>
            <div className="bw-profile__identity">
              <Avatar name={session.displayName} size="lg" />
              <dl className="bw-profile__facts">
                <div>
                  <dt>{t('details.displayName')}</dt>
                  <dd>{session.displayName}</dd>
                </div>
                <div>
                  <dt>{t('details.username')}</dt>
                  <dd>@{session.userName}</dd>
                </div>
                <div>
                  <dt>{t('details.role')}</dt>
                  <dd>{t(`roles.${session.role}`)}</dd>
                </div>
              </dl>
            </div>
          </Card>

          <Card title={t('password.title')} subtitle={t('password.subtitle')}>
            <form
              className="bw-profile__form"
              noValidate
              aria-busy={mutation.isPending}
              onSubmit={(event) =>
                void form.handleSubmit((values) => mutation.mutate(values))(event)
              }
            >
              {genericError && (
                <div className="bw-alert" role="alert">
                  {t('password.error')}
                </div>
              )}
              <Input
                label={t('password.current')}
                type="password"
                autoComplete="current-password"
                error={currentError}
                {...form.register('currentPassword')}
              />
              <Input
                label={t('password.new')}
                type="password"
                autoComplete="new-password"
                error={newError}
                {...form.register('newPassword')}
              />
              <Input
                label={t('password.confirm')}
                type="password"
                autoComplete="new-password"
                error={errors.confirmPassword?.message}
                {...form.register('confirmPassword')}
              />
              <div>
                <Button
                  type="submit"
                  iconLeft={<KeyRound size={17} />}
                  disabled={mutation.isPending}
                >
                  {mutation.isPending ? t('password.submitting') : t('password.submit')}
                </Button>
              </div>
            </form>
          </Card>
        </div>
      </div>

      {changed && (
        <div className="bw-toast-dock">
          <Toast
            tone="success"
            role="status"
            title={t('password.title')}
            onClose={() => setChanged(false)}
            closeLabel={tp('common.close')}
          >
            {t('password.success')}
          </Toast>
        </div>
      )}
    </main>
  )
}
