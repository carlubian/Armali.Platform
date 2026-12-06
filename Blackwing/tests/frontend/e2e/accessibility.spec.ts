import { expect, test, type Page } from '@playwright/test'
import {
  adminPassword,
  adminUserName,
  axeViolations,
  createTag,
  createUser,
  credentialsMissing,
  hasCredentials,
  send,
  signIn,
  uploadImage,
} from './support'

/**
 * Phase 6 accessibility pass: axe-core (WCAG 2.1 A and AA rules, colour
 * contrast excepted) on every screen, with content on it, must report no
 * violations.
 */
test.skip(!hasCredentials, credentialsMissing)
// axe-core is injected as a script, which the app's Content-Security-Policy refuses.
test.use({ bypassCSP: true })

async function expectNoViolations(page: Page, screen: string) {
  const violations = await axeViolations(page)
  expect
    .soft(violations, `${screen}: ${JSON.stringify(violations, null, 2)}`)
    .toEqual([])
}

test('the sign-in page has no accessibility violations', async ({ page }) => {
  await page.goto('/login')
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible()
  await expectNoViolations(page, 'Login')
})

test('the signed-in screens have no accessibility violations', async ({ page }) => {
  test.setTimeout(120_000)
  const userName = await createUser(page.request, 'e2e-a11y')
  await signIn(page, userName)

  // Content for every screen: one validated image, one waiting in the queue.
  const tag = await createTag(page.request, 'People', 'Axe Person')
  await createTag(page.request, 'Places', 'Axe Place')
  const validated = await uploadImage(page.request, 'validated.png', 11)
  const validate = await send(
    page.request,
    'POST',
    `/api/images/${validated}/validate`,
    {
      tagIds: [tag],
    },
  )
  expect(validate.ok()).toBe(true)
  await uploadImage(page.request, 'pending.png', 12)

  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Your images' })).toBeVisible()
  await expectNoViolations(page, 'Launcher')

  await page.goto('/upload')
  await expect(page.getByRole('button', { name: 'Choose images' })).toBeVisible()
  await expectNoViolations(page, 'Upload')

  await page.goto('/queue')
  await expect(page.getByRole('combobox', { name: 'People' })).toBeVisible()
  await expectNoViolations(page, 'Queue')
  await page.getByRole('combobox', { name: 'People' }).fill('axe')
  await expect(page.getByRole('option').first()).toBeVisible()
  await expectNoViolations(page, 'Queue with suggestions')

  await page.goto('/gallery')
  await expect(
    page.getByRole('group', { name: 'Images' }).getByRole('button'),
  ).toHaveCount(1)
  await expectNoViolations(page, 'Gallery')

  await page.getByRole('group', { name: 'Images' }).getByRole('button').first().click()
  const viewer = page.getByRole('dialog', { name: 'Image viewer' })
  await expect(
    viewer.getByRole('link', { name: 'Axe Person', exact: true }),
  ).toBeVisible()
  await expectNoViolations(page, 'Viewer')
  await page.keyboard.press('e')
  await expect(
    page.getByRole('dialog', { name: 'Image viewer, editing tags' }),
  ).toBeVisible()
  await expectNoViolations(page, 'Viewer editing')
  await page.keyboard.press('Escape')

  await page.goto('/tags/people')
  await expect(
    page.getByRole('button', { name: 'More actions for Axe Person' }),
  ).toBeVisible()
  await expectNoViolations(page, 'Tags')
  await page.getByRole('button', { name: 'More actions for Axe Person' }).click()
  await page.getByRole('menuitem', { name: /Delete…/ }).click()
  await expect(page.getByRole('button', { name: 'Delete tag' })).toBeVisible()
  await expectNoViolations(page, 'Tag delete dialog')
  await page.keyboard.press('Escape')

  await page.goto('/profile')
  await expect(page.getByRole('heading').first()).toBeVisible()
  await expectNoViolations(page, 'Profile')
})

test('account management has no accessibility violations', async ({ page }) => {
  await signIn(page, adminUserName!, adminPassword!)
  await page.goto('/admin/accounts')
  await expect(page.getByRole('button', { name: 'New account' })).toBeVisible()
  await expectNoViolations(page, 'Accounts')
  await page.getByRole('button', { name: 'New account' }).click()
  await expect(page.getByRole('dialog')).toBeVisible()
  await expectNoViolations(page, 'New account dialog')
})
