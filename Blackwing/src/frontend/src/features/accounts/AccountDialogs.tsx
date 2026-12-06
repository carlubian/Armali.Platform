import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { useMemo } from 'react'
import { useForm } from 'react-hook-form'
import { useTranslation } from 'react-i18next'
import { z } from 'zod'

import { accountsApi, type Account } from '@/app/api/accounts'
import { hasFieldProblem, problemCode } from '@/app/api/problems'
import type { Role } from '@/app/api/session'
import { Button, Dialog, Input, Select } from '@/components/ui'

const minimumPasswordLength = 12
const maximumDisplayNameLength = 100
// Mirrors ASP.NET Core Identity's default allowed user-name characters.
const userNamePattern = /^[A-Za-z0-9\-._@+]+$/
const roles: Role[] = ['User', 'Admin']

function useRoleOptions() {
  const { t } = useTranslation('accounts')
  return roles.map((role) => ({ value: role, label: t(`roleOptions.${role}`) }))
}

function FormError({ error }: { error: unknown }) {
  const { t } = useTranslation('accounts')
  if (error == null) return null
  const code = problemCode(error)
  const known =
    code === 'account.self_role_change' ||
    code === 'account.self_deletion' ||
    code === 'account.last_administrator' ||
    code === 'account.has_content'
  return (
    <div className="bw-alert" role="alert">
      {known ? t(`problems.${code}`) : t('actionError')}
    </div>
  )
}

interface DialogBaseProps {
  onClose: () => void
  onDone: (message: string) => void
}

export function CreateAccountDialog({ onClose, onDone }: DialogBaseProps) {
  const { t } = useTranslation('accounts')
  const roleOptions = useRoleOptions()
  const schema = useMemo(
    () =>
      z.object({
        userName: z
          .string()
          .trim()
          .min(1, t('create.usernameRequired'))
          .regex(userNamePattern, t('create.usernameInvalid')),
        password: z.string().min(minimumPasswordLength, t('create.passwordTooShort')),
        role: z.enum(['User', 'Admin']),
      }),
    [t],
  )
  type Values = z.infer<typeof schema>
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { userName: '', password: '', role: 'User' },
  })
  const mutation = useMutation({
    mutationFn: (values: Values) => accountsApi.create(values),
    onSuccess: (account) => onDone(t('create.success', { name: account.userName })),
  })

  const { errors } = form.formState
  const userNameError =
    errors.userName?.message ??
    (problemCode(mutation.error) === 'account.duplicate_user_name'
      ? t('create.usernameTaken')
      : hasFieldProblem(mutation.error, 'userName')
        ? t('create.usernameInvalid')
        : undefined)
  const passwordError =
    errors.password?.message ??
    (hasFieldProblem(mutation.error, 'password')
      ? t('create.passwordRejected')
      : undefined)
  const showGeneric =
    mutation.isError && userNameError === undefined && passwordError === undefined

  return (
    <Dialog
      open
      title={t('create.title')}
      description={t('create.subtitle')}
      onClose={onClose}
      closeLabel={t('common.close', { ns: 'platform' })}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t('actions.cancel')}
          </Button>
          <Button type="submit" form="bw-create-account" disabled={mutation.isPending}>
            {mutation.isPending ? t('create.submitting') : t('create.submit')}
          </Button>
        </>
      }
    >
      <form
        id="bw-create-account"
        className="bw-accounts__form"
        noValidate
        onSubmit={(event) =>
          void form.handleSubmit((values) => mutation.mutate(values))(event)
        }
      >
        {showGeneric && <FormError error={mutation.error} />}
        <Input
          label={t('create.username')}
          hint={t('create.usernameHint')}
          autoComplete="off"
          error={userNameError}
          {...form.register('userName')}
        />
        <Input
          label={t('create.password')}
          hint={t('create.passwordHint')}
          type="password"
          autoComplete="new-password"
          error={passwordError}
          {...form.register('password')}
        />
        <label className="bw-accounts__field">
          <span>{t('create.role')}</span>
          <Select options={roleOptions} {...form.register('role')} />
        </label>
      </form>
    </Dialog>
  )
}

interface AccountDialogProps extends DialogBaseProps {
  account: Account
}

export function EditAccountDialog({
  account,
  isSelf,
  onClose,
  onDone,
}: AccountDialogProps & { isSelf: boolean }) {
  const { t } = useTranslation('accounts')
  const roleOptions = useRoleOptions()
  const schema = useMemo(
    () =>
      z.object({
        displayName: z
          .string()
          .trim()
          .min(1, t('edit.displayNameRequired'))
          .max(maximumDisplayNameLength, t('edit.displayNameTooLong')),
        role: z.enum(['User', 'Admin']),
      }),
    [t],
  )
  type Values = z.infer<typeof schema>
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { displayName: account.displayName, role: account.role },
  })
  const mutation = useMutation({
    mutationFn: (values: Values) => accountsApi.update(account.id, values),
    onSuccess: (updated) => onDone(t('edit.success', { name: updated.displayName })),
  })

  return (
    <Dialog
      open
      title={t('edit.title')}
      description={t('edit.subtitle', { userName: account.userName })}
      onClose={onClose}
      closeLabel={t('common.close', { ns: 'platform' })}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t('actions.cancel')}
          </Button>
          <Button type="submit" form="bw-edit-account" disabled={mutation.isPending}>
            {mutation.isPending ? t('edit.submitting') : t('edit.submit')}
          </Button>
        </>
      }
    >
      <form
        id="bw-edit-account"
        className="bw-accounts__form"
        noValidate
        onSubmit={(event) =>
          void form.handleSubmit((values) => mutation.mutate(values))(event)
        }
      >
        {mutation.isError && <FormError error={mutation.error} />}
        <Input
          label={t('edit.displayName')}
          error={form.formState.errors.displayName?.message}
          {...form.register('displayName')}
        />
        <div className="bw-accounts__field">
          <label className="bw-accounts__field">
            <span>{t('edit.role')}</span>
            <Select
              options={roleOptions}
              disabled={isSelf}
              aria-describedby={isSelf ? 'bw-edit-account-role-hint' : undefined}
              {...form.register('role')}
            />
          </label>
          {isSelf && (
            <small id="bw-edit-account-role-hint">{t('edit.ownRoleLocked')}</small>
          )}
        </div>
      </form>
    </Dialog>
  )
}

export function ResetPasswordDialog({ account, onClose, onDone }: AccountDialogProps) {
  const { t } = useTranslation('accounts')
  const schema = useMemo(
    () =>
      z
        .object({
          password: z.string().min(minimumPasswordLength, t('reset.passwordTooShort')),
          confirm: z.string(),
        })
        .refine((values) => values.password === values.confirm, {
          path: ['confirm'],
          message: t('reset.mismatch'),
        }),
    [t],
  )
  type Values = z.infer<typeof schema>
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { password: '', confirm: '' },
  })
  const mutation = useMutation({
    mutationFn: (values: Values) =>
      accountsApi.resetPassword(account.id, values.password),
    onSuccess: () => onDone(t('reset.success', { name: account.displayName })),
  })
  const { errors } = form.formState
  const passwordError =
    errors.password?.message ??
    (hasFieldProblem(mutation.error, 'newPassword')
      ? t('reset.passwordRejected')
      : undefined)

  return (
    <Dialog
      open
      title={t('reset.title')}
      description={t('reset.subtitle', { name: account.displayName })}
      onClose={onClose}
      closeLabel={t('common.close', { ns: 'platform' })}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t('actions.cancel')}
          </Button>
          <Button type="submit" form="bw-reset-password" disabled={mutation.isPending}>
            {mutation.isPending ? t('reset.submitting') : t('reset.submit')}
          </Button>
        </>
      }
    >
      <form
        id="bw-reset-password"
        className="bw-accounts__form"
        noValidate
        onSubmit={(event) =>
          void form.handleSubmit((values) => mutation.mutate(values))(event)
        }
      >
        {mutation.isError && passwordError === undefined && (
          <FormError error={mutation.error} />
        )}
        <Input
          label={t('reset.password')}
          type="password"
          autoComplete="new-password"
          error={passwordError}
          {...form.register('password')}
        />
        <Input
          label={t('reset.confirm')}
          type="password"
          autoComplete="new-password"
          error={errors.confirm?.message}
          {...form.register('confirm')}
        />
      </form>
    </Dialog>
  )
}

export function DeleteAccountDialog({ account, onClose, onDone }: AccountDialogProps) {
  const { t } = useTranslation('accounts')
  const mutation = useMutation({
    mutationFn: () => accountsApi.remove(account.id),
    onSuccess: () => onDone(t('remove.success', { name: account.displayName })),
  })

  return (
    <Dialog
      open
      title={t('remove.title')}
      onClose={onClose}
      closeLabel={t('common.close', { ns: 'platform' })}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t('actions.cancel')}
          </Button>
          <Button
            variant="danger"
            disabled={mutation.isPending}
            onClick={() => mutation.mutate()}
          >
            {mutation.isPending ? t('remove.deleting') : t('remove.confirm')}
          </Button>
        </>
      }
    >
      <div className="bw-accounts__form">
        {mutation.isError && <FormError error={mutation.error} />}
        <p>{t('remove.body', { name: account.displayName })}</p>
      </div>
    </Dialog>
  )
}
