import { ArrowLeft, LoaderCircle, LogOut, UserRound, UsersRound } from 'lucide-react'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, Outlet, useLocation, useNavigate } from 'react-router-dom'

import { useSession } from '@/app/session/SessionContext'
import { Avatar, IconButton, Toast, Tooltip } from '@/components/ui'
import { UploadIndicator } from '@/features/upload/UploadIndicator'

import { BrandMark } from './BrandMark'
import './AppShell.css'

export function AppShell() {
  const { t } = useTranslation('platform')
  const { session, isAdmin, signOut } = useSession()
  const location = useLocation()
  const navigate = useNavigate()
  const isLauncher = location.pathname === '/'
  const [isSigningOut, setIsSigningOut] = useState(false)
  const [signOutFailed, setSignOutFailed] = useState(false)

  async function handleSignOut() {
    setIsSigningOut(true)
    setSignOutFailed(false)
    try {
      await signOut()
    } catch {
      setSignOutFailed(true)
      setIsSigningOut(false)
    }
  }

  return (
    <div className="bw-shell">
      <header className="bw-topbar">
        <div className="bw-topbar__left">
          <Link className="bw-brand" to="/" aria-label={t('shell.home')}>
            <BrandMark />
            <span className="bw-brand__name">{t('app.name')}</span>
          </Link>
          <span className="bw-brand__suite">{t('app.suite')}</span>
          {!isLauncher && (
            <button
              className="bw-back"
              type="button"
              onClick={() => void navigate('/')}
            >
              <ArrowLeft size={16} aria-hidden="true" /> {t('shell.launcher')}
            </button>
          )}
        </div>
        <div className="bw-topbar__right">
          <UploadIndicator />
          {isAdmin && (
            <Tooltip label={t('shell.accounts')} side="bottom">
              <IconButton
                label={t('shell.accounts')}
                icon={<UsersRound />}
                onClick={() => void navigate('/admin/accounts')}
              />
            </Tooltip>
          )}
          <Tooltip label={t('shell.profile')} side="bottom">
            <IconButton
              label={t('shell.profile')}
              icon={<UserRound />}
              onClick={() => void navigate('/profile')}
            />
          </Tooltip>
          <Tooltip label={t('shell.signOut')} side="bottom">
            <IconButton
              label={isSigningOut ? t('shell.signingOut') : t('shell.signOut')}
              icon={isSigningOut ? <LoaderCircle className="bw-spin" /> : <LogOut />}
              onClick={() => void handleSignOut()}
              disabled={isSigningOut}
              aria-busy={isSigningOut}
            />
          </Tooltip>
          <span className="bw-divider" />
          <Avatar name={session?.displayName ?? ''} status="online" />
        </div>
      </header>
      {signOutFailed && (
        <div className="bw-shell__notice">
          <Toast
            tone="danger"
            role="alert"
            title={t('shell.signOutErrorTitle')}
            onClose={() => setSignOutFailed(false)}
            closeLabel={t('common.close')}
          >
            {t('shell.signOutErrorBody')}
          </Toast>
        </div>
      )}
      <Outlet />
    </div>
  )
}
