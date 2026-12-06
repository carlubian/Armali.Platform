import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { ArrowRight, Lock, TriangleAlert, UserRound } from 'lucide-react'
import { useMemo } from 'react'
import { useForm } from 'react-hook-form'
import { useTranslation } from 'react-i18next'
import { Navigate, useNavigate } from 'react-router-dom'
import { z } from 'zod'

import { isApiError } from '@/app/api/errors'
import { sessionApi } from '@/app/api/session'
import { useSession } from '@/app/session/SessionContext'
import { LoadingScreen } from '@/components/feedback/LoadingScreen'
import { BrandMark } from '@/components/shell/BrandMark'
import { Button, Input } from '@/components/ui'

import './LoginPage.css'

export function LoginPage() {
  const { t } = useTranslation('auth')
  const { t: tp } = useTranslation('platform')
  const { status, refresh } = useSession()
  const navigate = useNavigate()

  const schema = useMemo(
    () =>
      z.object({
        userName: z.string().trim().min(1, t('usernameRequired')),
        password: z.string().min(1, t('passwordRequired')),
      }),
    [t],
  )
  type LoginValues = z.infer<typeof schema>

  const {
    register,
    handleSubmit,
    setFocus,
    formState: { errors },
  } = useForm<LoginValues>({
    resolver: zodResolver(schema),
    defaultValues: { userName: '', password: '' },
  })

  const mutation = useMutation({
    mutationFn: (values: LoginValues) => sessionApi.signIn(values),
    onSuccess: async () => {
      await refresh()
      void navigate('/', { replace: true })
    },
    onError: () => setFocus('userName'),
  })

  if (status === 'loading') return <LoadingScreen />
  if (status === 'authenticated') return <Navigate to="/" replace />

  const submit = handleSubmit((values) => mutation.mutate(values))

  // A wrong user name and a wrong password are reported identically so the form
  // never reveals which accounts exist.
  const formError = (() => {
    if (!mutation.isError) return null
    const error = mutation.error
    if (isApiError(error)) {
      if (error.status === 429) return t('errorRateLimited')
      if (error.kind === 'authentication-expired' || error.kind === 'validation') {
        return t('errorInvalid')
      }
    }
    return t('errorGeneric')
  })()

  return (
    <main className="bw-login armali-aurora">
      <form
        className="bw-login__card"
        onSubmit={(event) => void submit(event)}
        aria-busy={mutation.isPending}
        noValidate
      >
        <div className="bw-login__brand">
          <BrandMark size={52} />
          <span className="bw-login__brand-name">{tp('app.name')}</span>
        </div>

        <h1 className="bw-login__title">{t('title')}</h1>
        <p className="bw-login__sub">{t('subtitle')}</p>

        {formError != null && (
          <div className="bw-login__error" role="alert">
            <TriangleAlert size={17} aria-hidden="true" />
            <span>{formError}</span>
          </div>
        )}

        <div className="bw-login__fields">
          <Input
            label={t('usernameLabel')}
            placeholder={t('usernamePlaceholder')}
            autoComplete="username"
            iconLeft={<UserRound size={17} />}
            error={errors.userName?.message}
            {...register('userName')}
          />
          <Input
            label={t('passwordLabel')}
            type="password"
            placeholder={t('passwordPlaceholder')}
            autoComplete="current-password"
            iconLeft={<Lock size={17} />}
            error={errors.password?.message}
            {...register('password')}
          />
        </div>

        <Button
          type="submit"
          block
          size="lg"
          disabled={mutation.isPending}
          iconRight={mutation.isPending ? undefined : <ArrowRight size={18} />}
        >
          {mutation.isPending ? t('submitting') : t('submit')}
        </Button>

        <p className="bw-login__foot">{t('footer')}</p>
      </form>
    </main>
  )
}
