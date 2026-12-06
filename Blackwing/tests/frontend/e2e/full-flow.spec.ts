import { expect, test } from '@playwright/test'
import { createUser, credentialsMissing, hasCredentials, png, signIn } from './support'

/**
 * Phase 6 acceptance journey, keyboard first where the requirements say so:
 * upload → queue (tag, validate) → gallery → viewer → delete a tag → the image
 * left without tags goes back to the queue.
 */
test.skip(!hasCredentials, credentialsMissing)

test('an image travels from upload to the gallery and back to the queue', async ({
  page,
}) => {
  test.setTimeout(120_000)
  // The Content-Security-Policy must not block anything the app does.
  const blocked: string[] = []
  page.on('console', (message) => {
    if (
      message.type() === 'error' &&
      message.text().includes('Content Security Policy')
    )
      blocked.push(message.text())
  })
  const userName = await createUser(page.request, 'e2e-flow')
  await signIn(page, userName)
  const person = 'Flow Person'
  const place = 'Flow Place'

  // Upload two images.
  await page
    .getByRole('link', { name: /Upload/ })
    .first()
    .click()
  await expect(page).toHaveURL(/\/upload$/)
  // One at a time, so the queue (arrival order) has a known order.
  const input = page.getByTestId('upload-input')
  await input.setInputFiles({
    name: 'only-person.png',
    mimeType: 'image/png',
    buffer: png(1),
  })
  await expect(page.getByText('In the queue', { exact: true })).toHaveCount(1, {
    timeout: 30_000,
  })
  await input.setInputFiles({
    name: 'person-and-place.png',
    mimeType: 'image/png',
    buffer: png(2),
  })
  await expect(page.getByText('In the queue', { exact: true })).toHaveCount(2, {
    timeout: 30_000,
  })
  await page.getByRole('link', { name: 'Start tagging' }).click()

  // Queue: tag and validate both with the keyboard.
  await expect(page).toHaveURL(/\/queue$/)
  await expect(page.getByText('only-person.png').first()).toBeVisible()
  const people = page.getByRole('combobox', { name: 'People' })
  const places = page.getByRole('combobox', { name: 'Places' })
  await people.fill(person)
  await expect(
    page.getByRole('option', { name: `Create “${person}” in People` }),
  ).toBeVisible()
  await people.press('Enter')
  await expect(page.getByRole('button', { name: `Remove ${person}` })).toBeVisible()
  await people.press('Control+Enter')

  await expect(page.getByText('person-and-place.png').first()).toBeVisible()
  await people.fill('flow')
  await expect(page.getByRole('option', { name: new RegExp(person) })).toBeVisible()
  await people.press('Enter')
  await places.fill(place)
  await expect(
    page.getByRole('option', { name: `Create “${place}” in Places` }),
  ).toBeVisible()
  await places.press('Enter')
  await expect(page.getByRole('button', { name: `Remove ${place}` })).toBeVisible()
  await places.press('Control+Enter')
  await expect(page.getByRole('heading', { name: 'All caught up' })).toBeVisible()

  // Gallery and viewer.
  await page.goto('/gallery')
  await expect(page.getByLabel('Filters').getByText('2 images')).toBeVisible()
  const thumbnails = page.getByRole('group', { name: 'Images' }).getByRole('button')
  await expect(thumbnails).toHaveCount(2)
  await thumbnails.first().focus()
  await page.keyboard.press('Enter')
  const viewer = page.getByRole('dialog', { name: 'Image viewer' })
  await expect(viewer).toBeVisible()
  await expect(page).toHaveURL(/[?&]image=/)
  await expect(viewer.getByLabel('1 / 2', { exact: true })).toBeVisible()
  await page.keyboard.press('ArrowRight')
  await expect(viewer.getByLabel('2 / 2', { exact: true })).toBeVisible()
  await expect(viewer.getByRole('link', { name: person, exact: true })).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(viewer).toBeHidden()
  await expect(page).not.toHaveURL(/[?&]image=/)

  // Delete the person tag: the image with no other tag goes back to the queue.
  await page.goto('/tags/people')
  await page.getByRole('button', { name: `More actions for ${person}` }).click()
  await page.getByRole('menuitem', { name: /Delete…/ }).click()
  const dialog = page.getByRole('alertdialog')
  await expect(
    dialog.getByText('have no other tag, so they go back to the queue'),
  ).toBeVisible()
  await dialog.getByRole('button', { name: 'Delete tag' }).click()
  await expect(
    page.getByText(`Deleted “${person}”. 1 image went back to the queue.`),
  ).toBeVisible()

  await page.goto('/gallery')
  await expect(
    page.getByLabel('Filters').getByText('1 image', { exact: true }),
  ).toBeVisible()
  await page.goto('/queue')
  await expect(page.getByText('only-person.png').first()).toBeVisible()
  await expect(page.getByRole('heading', { name: 'All caught up' })).toHaveCount(0)
  expect(blocked).toEqual([])
})
