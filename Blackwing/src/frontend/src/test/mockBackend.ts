import { vi } from 'vitest'

export function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: {
      'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json',
    },
  })
}

export function noContent(): Response {
  return new Response(null, { status: 204 })
}

export function urlOf(input: RequestInfo | URL): string {
  return typeof input === 'string'
    ? input
    : input instanceof URL
      ? input.pathname + input.search
      : input.url
}

export type Handler = (request: {
  method: string
  url: string
  body: unknown
}) => Response | Promise<Response> | undefined

/**
 * Replaces `fetch` with a route table. The antiforgery endpoint always answers;
 * any request no handler claims fails the test loudly.
 */
export function mockFetch(handler: Handler) {
  return vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
    const url = urlOf(input)
    const method = init?.method ?? 'GET'
    if (url === '/api/session/antiforgery') return json({ csrfToken: 'token' })

    const body =
      typeof init?.body === 'string' ? (JSON.parse(init.body) as unknown) : undefined
    const response = await handler({ method, url, body })
    if (response === undefined) throw new Error(`Unexpected request: ${method} ${url}`)
    return response
  })
}

export const adminSession = {
  userId: 1,
  userName: 'carlos',
  displayName: 'Carlos',
  role: 'Admin',
}

export const userSession = {
  userId: 2,
  userName: 'lucia',
  displayName: 'Lucía',
  role: 'User',
}
