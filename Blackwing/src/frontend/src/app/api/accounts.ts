import { apiRequest } from './client'
import type { Role } from './session'

export interface Account {
  id: number
  userName: string
  displayName: string
  role: Role
  createdAt: string
}

export interface CreateAccountRequest {
  userName: string
  password: string
  role: Role
}

export interface UpdateAccountRequest {
  displayName: string
  role: Role
}

export const accountsQueryKey = ['accounts'] as const

export const accountsApi = {
  list: (signal?: AbortSignal) => apiRequest<Account[]>('/api/accounts', { signal }),
  create: (request: CreateAccountRequest) =>
    apiRequest<Account>('/api/accounts', {
      method: 'POST',
      body: JSON.stringify(request),
    }),
  update: (id: number, request: UpdateAccountRequest) =>
    apiRequest<Account>(`/api/accounts/${id}`, {
      method: 'PUT',
      body: JSON.stringify(request),
    }),
  resetPassword: (id: number, newPassword: string) =>
    apiRequest<void>(`/api/accounts/${id}/password`, {
      method: 'POST',
      body: JSON.stringify({ newPassword }),
    }),
  remove: (id: number) => apiRequest<void>(`/api/accounts/${id}`, { method: 'DELETE' }),
}
