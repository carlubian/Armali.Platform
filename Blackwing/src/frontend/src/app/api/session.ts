import { apiRequest, resetCsrfToken } from './client'

export type Role = 'User' | 'Admin'

export interface Session {
  userId: number
  userName: string
  displayName: string
  role: Role
}

export interface SignInCredentials {
  userName: string
  password: string
}

export interface ChangePasswordRequest {
  currentPassword: string
  newPassword: string
}

export const sessionApi = {
  getSession: (signal?: AbortSignal) => apiRequest<Session>('/api/session', { signal }),
  signIn: async (credentials: SignInCredentials, signal?: AbortSignal) => {
    await apiRequest<void>('/api/session', {
      method: 'POST',
      body: JSON.stringify(credentials),
      // A 401 here means invalid credentials, not an expired session.
      suppressSessionExpired: true,
      signal,
    })
    // Antiforgery tokens are bound to the identity that requested them; the one
    // used to sign in belonged to the anonymous user.
    resetCsrfToken()
  },
  signOut: async (signal?: AbortSignal) => {
    await apiRequest<void>('/api/session', { method: 'DELETE', signal })
    resetCsrfToken()
  },
  changePassword: (request: ChangePasswordRequest, signal?: AbortSignal) =>
    apiRequest<void>('/api/session/password', {
      method: 'POST',
      body: JSON.stringify(request),
      signal,
    }),
}
