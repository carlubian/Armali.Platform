import { useQuery, useQueryClient } from '@tanstack/react-query'
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  type PropsWithChildren,
} from 'react'
import { useNavigate } from 'react-router-dom'

import { resetCsrfToken, SESSION_EXPIRED_EVENT } from '@/app/api/client'
import { isApiError } from '@/app/api/errors'
import { sessionApi, type Session } from '@/app/api/session'

export const sessionQueryKey = ['session'] as const

export type SessionStatus =
  | 'loading'
  | 'authenticated'
  | 'unauthenticated'
  | 'unavailable'

interface SessionContextValue {
  status: SessionStatus
  session: Session | null
  isAdmin: boolean
  refresh: () => Promise<void>
  signOut: () => Promise<void>
}

const SessionContext = createContext<SessionContextValue | null>(null)

async function loadSession(signal?: AbortSignal): Promise<Session | null> {
  try {
    return await sessionApi.getSession(signal)
  } catch (error) {
    if (isApiError(error) && error.kind === 'authentication-expired') return null
    throw error
  }
}

export function SessionProvider({ children }: PropsWithChildren) {
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const sessionQuery = useQuery({
    queryKey: sessionQueryKey,
    queryFn: ({ signal }) => loadSession(signal),
    staleTime: 30_000,
  })

  // Any 401 from the API means the cookie expired or was revoked: drop all
  // cached data and send the user to the login page.
  const expireSession = useCallback(() => {
    queryClient.clear()
    queryClient.setQueryData(sessionQueryKey, null)
    resetCsrfToken()
    void navigate('/login', { replace: true })
  }, [navigate, queryClient])

  useEffect(() => {
    window.addEventListener(SESSION_EXPIRED_EVENT, expireSession)
    return () => window.removeEventListener(SESSION_EXPIRED_EVENT, expireSession)
  }, [expireSession])

  const refresh = useCallback(async () => {
    await queryClient.invalidateQueries({ queryKey: sessionQueryKey })
  }, [queryClient])

  const signOut = useCallback(async () => {
    await sessionApi.signOut()
    expireSession()
  }, [expireSession])

  const session = sessionQuery.data ?? null
  let status: SessionStatus = 'loading'
  if (sessionQuery.isError) {
    status = 'unavailable'
  } else if (sessionQuery.isSuccess) {
    status = session === null ? 'unauthenticated' : 'authenticated'
  }

  const value = useMemo(
    () => ({
      status,
      session,
      isAdmin: session?.role === 'Admin',
      refresh,
      signOut,
    }),
    [refresh, session, signOut, status],
  )

  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>
}

export function useSession(): SessionContextValue {
  const value = useContext(SessionContext)
  if (value === null) throw new Error('useSession must be used inside SessionProvider.')
  return value
}
