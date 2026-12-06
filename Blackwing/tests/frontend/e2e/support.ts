import { join } from 'node:path'
import { deflateSync, crc32 } from 'node:zlib'
import { expect, type APIRequestContext, type Page } from '@playwright/test'

/**
 * Helpers shared by the end-to-end specs. They run against a live stack and
 * need an administrator's credentials in BLACKWING_E2E_USERNAME and
 * BLACKWING_E2E_PASSWORD; each journey creates its own throwaway account, so it
 * starts from an empty collection.
 */
export const adminUserName = process.env.BLACKWING_E2E_USERNAME
export const adminPassword = process.env.BLACKWING_E2E_PASSWORD
export const hasCredentials = !!adminUserName && !!adminPassword
export const credentialsMissing =
  'Requires a running stack and BLACKWING_E2E_USERNAME / BLACKWING_E2E_PASSWORD.'

export const userPassword = 'E2E-password-123'

async function csrfToken(request: APIRequestContext): Promise<string> {
  const response = await request.get('/api/session/antiforgery')
  expect(response.ok()).toBe(true)
  const body = (await response.json()) as { csrfToken: string }
  return body.csrfToken
}

/** Sends a state-changing API request with the antiforgery token, as the SPA does. */
export async function send(
  request: APIRequestContext,
  method: 'POST' | 'PUT' | 'PATCH' | 'DELETE',
  url: string,
  data?: unknown,
) {
  const token = await csrfToken(request)
  return request.fetch(url, {
    method,
    data,
    headers: { 'X-CSRF-TOKEN': token },
  })
}

/** Creates a User account through the API, signed in as the administrator. */
export async function createUser(request: APIRequestContext, prefix: string) {
  const userName = `${prefix}-${Date.now()}-${Math.floor(Math.random() * 1000)}`
  const signIn = await send(request, 'POST', '/api/session', {
    userName: adminUserName,
    password: adminPassword,
  })
  expect(signIn.status()).toBe(204)
  const created = await send(request, 'POST', '/api/accounts', {
    userName,
    password: userPassword,
    role: 'User',
  })
  expect(created.status()).toBe(201)
  await send(request, 'DELETE', '/api/session')
  return userName
}

/** Signs in through the login page and waits for the launcher. */
export async function signIn(page: Page, userName: string, password = userPassword) {
  await page.goto('/login')
  await page.getByLabel('Username').fill(userName)
  await page.getByLabel('Password').fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('heading', { name: 'Your images' })).toBeVisible()
}

/**
 * A valid PNG of one solid colour. Different seeds give different bytes, so
 * the images are not flagged as duplicates of each other.
 */
export function png(seed: number, width = 96, height = 64): Buffer {
  const [r, g, b] = [(seed * 67) % 256, (seed * 131 + 40) % 256, (seed * 29 + 90) % 256]
  const row = Buffer.alloc(1 + width * 3)
  for (let x = 0; x < width; x++) row.set([r, g, b], 1 + x * 3)
  const raw = Buffer.concat(Array.from({ length: height }, () => row))

  const chunk = (type: string, data: Buffer) => {
    const length = Buffer.alloc(4)
    length.writeUInt32BE(data.length)
    const body = Buffer.concat([Buffer.from(type, 'ascii'), data])
    const crc = Buffer.alloc(4)
    crc.writeUInt32BE(crc32(body))
    return Buffer.concat([length, body, crc])
  }
  const header = Buffer.alloc(13)
  header.writeUInt32BE(width, 0)
  header.writeUInt32BE(height, 4)
  header.set([8, 2, 0, 0, 0], 8) // 8-bit RGB, no interlace
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header),
    chunk('IDAT', deflateSync(raw)),
    chunk('IEND', Buffer.alloc(0)),
  ])
}

/** Uploads one image as the signed-in user and waits until it is in the queue. */
export async function uploadImage(
  request: APIRequestContext,
  fileName: string,
  seed: number,
) {
  const token = await csrfToken(request)
  const response = await request.post('/api/images/uploads', {
    headers: {
      'X-CSRF-TOKEN': token,
      'X-File-Name': encodeURIComponent(fileName),
      'Content-Type': 'application/octet-stream',
    },
    data: png(seed),
  })
  expect(response.status()).toBe(202)
  const { id } = (await response.json()) as { id: string }
  await expect
    .poll(async () => {
      const status = await request.get(`/api/images/status?id=${id}`)
      const [item] = (await status.json()) as { status: string }[]
      return item?.status
    })
    .toBe('Pending')
  return id
}

/** Creates a tag as the signed-in user. */
export async function createTag(
  request: APIRequestContext,
  category: 'People' | 'Places' | 'Topics',
  name: string,
) {
  const response = await send(request, 'POST', '/api/tags', { category, name })
  expect(response.status()).toBe(201)
  return ((await response.json()) as { id: string }).id
}

/**
 * The WCAG 2.1 A/AA violations axe-core finds on the current page. Colour
 * contrast is not checked: the Armali palette's filled buttons and secondary
 * text sit below 4.5:1, an accepted v1 deviation (see docs/ACCEPTANCE.md).
 */
export async function axeViolations(page: Page) {
  // Let entrance transitions finish: half-faded text would fail contrast.
  // Endless ones (spinners) are left alone.
  await page.evaluate(() =>
    Promise.all(
      document
        .getAnimations()
        .filter(
          (animation) => animation.effect?.getComputedTiming().endTime !== Infinity,
        )
        // A cancelled animation rejects its promise; it is done either way.
        .map((animation) => animation.finished.catch(() => undefined)),
    ),
  )
  // Playwright runs from src/frontend, where axe-core is installed.
  await page.addScriptTag({
    path: join(process.cwd(), 'node_modules', 'axe-core', 'axe.min.js'),
  })
  return page.evaluate(async () => {
    const axe = (window as unknown as { axe: typeof import('axe-core') }).axe
    const results = await axe.run(document, {
      runOnly: {
        type: 'tag',
        values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'],
      },
      rules: { 'color-contrast': { enabled: false } },
    })
    return results.violations.map((violation) => ({
      id: violation.id,
      impact: violation.impact,
      help: violation.help,
      nodes: violation.nodes.map((node) => ({
        target: node.target.join(' '),
        html: node.html.slice(0, 160),
        summary: node.failureSummary,
      })),
    }))
  })
}
