import { expect, test } from '@playwright/test'

/**
 * Phase 0 acceptance journey against a running stack: an administrator signs
 * in, creates a user, and that user signs in and sees the launcher.
 *
 * Needs the seeded administrator's credentials in BLACKWING_E2E_USERNAME and
 * BLACKWING_E2E_PASSWORD (the Compose stack's BLACKWING_BOOTSTRAP_* values);
 * without them the spec is skipped.
 */
const adminUserName = process.env.BLACKWING_E2E_USERNAME
const adminPassword = process.env.BLACKWING_E2E_PASSWORD

test.skip(
  !adminUserName || !adminPassword,
  'Requires a running stack and BLACKWING_E2E_USERNAME / BLACKWING_E2E_PASSWORD.',
)

test('an administrator creates a user who can sign in', async ({ page }) => {
  const userName = `e2e-${Date.now()}`
  const password = 'E2E-password-123'

  await page.goto('/')
  await expect(page).toHaveURL(/\/login$/)
  await page.getByLabel('Username').fill(adminUserName!)
  await page.getByLabel('Password').fill(adminPassword!)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('heading', { name: 'Your images' })).toBeVisible()

  await page.getByRole('button', { name: 'Accounts' }).click()
  await page.getByRole('button', { name: 'New account' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Username').fill(userName)
  await dialog.getByLabel('Initial password').fill(password)
  await dialog.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByText(`@${userName}`)).toBeVisible()

  await page.getByRole('button', { name: 'Sign out' }).click()
  await expect(page).toHaveURL(/\/login$/)

  await page.getByLabel('Username').fill(userName)
  await page.getByLabel('Password').fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('heading', { name: 'Your images' })).toBeVisible()
  await expect(page.getByText(new RegExp(`, ${userName}$`))).toBeVisible()
  await expect(page.getByRole('button', { name: 'Accounts' })).toHaveCount(0)
})
