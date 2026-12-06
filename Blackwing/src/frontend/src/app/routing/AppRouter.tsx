import type { ReactNode } from 'react'
import { Navigate, Route, Routes, useNavigate } from 'react-router-dom'

import { AppErrorBoundary } from '@/app/errors/AppErrorBoundary'
import { useSession } from '@/app/session/SessionContext'
import { LoadingScreen } from '@/components/feedback/LoadingScreen'
import {
  AccessDenied,
  NotFound,
  ServiceUnavailable,
} from '@/components/feedback/SystemScreens'
import { AppShell } from '@/components/shell/AppShell'
import { AccountsPage } from '@/features/accounts/AccountsPage'
import { LoginPage } from '@/features/auth/LoginPage'
import { GalleryPage } from '@/features/gallery/GalleryPage'
import { LauncherPage } from '@/features/launcher/LauncherPage'
import { ProfilePage } from '@/features/profile/ProfilePage'
import { QueuePage } from '@/features/queue/QueuePage'
import { TagsPage } from '@/features/tags/TagsPage'
import { UploadManagerProvider } from '@/features/upload/UploadManagerContext'
import { UploadPage } from '@/features/upload/UploadPage'

function ProtectedRoutes() {
  const { status, refresh } = useSession()
  if (status === 'loading') return <LoadingScreen />
  if (status === 'unavailable')
    return <ServiceUnavailable onRetry={() => void refresh()} />
  if (status === 'unauthenticated') return <Navigate to="/login" replace />
  // The upload manager outlives page changes, so a batch keeps going (and stays
  // visible in the top bar) while the user moves around the app.
  return (
    <UploadManagerProvider>
      <AppShell />
    </UploadManagerProvider>
  )
}

function AdminOnly({ children }: { children: ReactNode }) {
  const { isAdmin } = useSession()
  return isAdmin ? children : <AccessDenied />
}

function FeatureBoundary({ children }: { children: ReactNode }) {
  const navigate = useNavigate()
  return (
    <AppErrorBoundary onReturnToLauncher={() => void navigate('/')}>
      {children}
    </AppErrorBoundary>
  )
}

export function AppRouter() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route element={<ProtectedRoutes />}>
        <Route
          index
          element={
            <FeatureBoundary>
              <LauncherPage />
            </FeatureBoundary>
          }
        />
        <Route
          path="profile"
          element={
            <FeatureBoundary>
              <ProfilePage />
            </FeatureBoundary>
          }
        />
        <Route
          path="upload"
          element={
            <FeatureBoundary>
              <UploadPage />
            </FeatureBoundary>
          }
        />
        <Route
          path="queue"
          element={
            <FeatureBoundary>
              <QueuePage />
            </FeatureBoundary>
          }
        />
        <Route
          path="gallery"
          element={
            <FeatureBoundary>
              <GalleryPage />
            </FeatureBoundary>
          }
        />
        <Route
          path="tags/:category"
          element={
            <FeatureBoundary>
              <TagsPage />
            </FeatureBoundary>
          }
        />
        <Route path="tags" element={<Navigate to="/tags/people" replace />} />
        <Route
          path="admin/accounts"
          element={
            <FeatureBoundary>
              <AdminOnly>
                <AccountsPage />
              </AdminOnly>
            </FeatureBoundary>
          }
        />
        <Route path="*" element={<NotFound />} />
      </Route>
    </Routes>
  )
}
