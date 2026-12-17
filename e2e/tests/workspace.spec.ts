import { expect, test } from '@playwright/test'
import type { Page } from '@playwright/test'

async function signIn(page: Page, email: string, dashboard: string) {
  const password = process.env.WBP_PLAYWRIGHT_PASSWORD
  if (!password) throw new Error('The isolated Playwright API did not supply a test password.')
  await page.goto('/login')
  await page.getByLabel('Email address').fill(email)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(page).toHaveURL(`/dashboard/${dashboard}`)
}

async function searchTomorrow(page: Page, resourceType: '1' | '2') {
  await page.goto('/availability')
  const tomorrow = new Date()
  tomorrow.setDate(tomorrow.getDate() + 1)
  const date = `${tomorrow.getFullYear()}-${String(tomorrow.getMonth() + 1).padStart(2, '0')}-${String(tomorrow.getDate()).padStart(2, '0')}`
  await page.getByLabel('Resource type').selectOption(resourceType)
  await page.getByLabel('Date', { exact: true }).fill(date)
  await page.getByLabel('Start time').fill('10:00')
  await page.getByLabel('End time').fill('11:00')
}

test.describe('Mobile authentication', () => {
  test.use({ viewport: { width: 390, height: 844 } })

  test('requires sign-in, restricts Employee access, and logs out', async ({ page }) => {
    await page.goto('/dashboard/employee')
    await expect(page).toHaveURL('/login')
    await signIn(page, 'emp1@wbp.com', 'employee')
    await page.goto('/manager/approvals')
    await expect(page.getByRole('heading', { name: 'Access denied' })).toBeVisible()
    await page.goto('/admin/resources')
    await expect(page.getByRole('heading', { name: 'Access denied' })).toBeVisible()

    await page.getByRole('button', { name: 'Open navigation' }).click()
    await page.getByRole('button', { name: 'Log out' }).click()
    await expect(page).toHaveURL('/login')
    await page.goto('/dashboard/employee')
    await expect(page).toHaveURL('/login')
  })
})

test('books a desk, rejects a stale overlapping request, and cancels the booking', async ({ page, browser }) => {
  await signIn(page, 'emp1@wbp.com', 'employee')
  await searchTomorrow(page, '2')
  await page.getByRole('button', { name: 'Search availability' }).click()
  const results = page.getByRole('region', { name: 'Availability results' })
  const availableDesk = results.getByRole('link', { name: /^Book / }).first()
  await expect(availableDesk).toBeVisible()
  const bookingPath = await availableDesk.getAttribute('href')
  if (!bookingPath) throw new Error('Expected the available desk to have a booking link.')

  const secondContext = await browser.newContext({ baseURL: new URL(page.url()).origin })
  try {
    const secondEmployee = await secondContext.newPage()
    await signIn(secondEmployee, 'emp2@wbp.com', 'employee')
    await secondEmployee.goto(bookingPath)
    const staleSubmission = secondEmployee.getByRole('button', { name: 'Confirm booking' })
    await expect(staleSubmission).toBeEnabled()

    await availableDesk.click()
    await page.getByRole('button', { name: 'Confirm booking' }).click()
    await expect(page.getByRole('heading', { name: 'Booking details' })).toBeVisible()
    await expect(page.getByText('Booked', { exact: true })).toBeVisible()

    const conflictResponse = secondEmployee.waitForResponse(response =>
      response.url().endsWith('/api/v1/bookings') && response.request().method() === 'POST',
    )
    await staleSubmission.click()
    expect((await conflictResponse).status()).toBe(409)
    await expect(secondEmployee.getByRole('alert')).toContainText('already booked')

    await page.getByRole('button', { name: 'Cancel booking', exact: true }).click()
    await page.getByRole('button', { name: 'Confirm cancellation' }).click()
    await expect(page.getByText('Cancelled', { exact: true }).first()).toBeVisible()
    await page.reload()
    await expect(page.getByRole('button', { name: 'Cancel booking', exact: true })).toHaveCount(0)
    await expect(page.getByText('Cancelled', { exact: true }).first()).toBeVisible()
  } finally {
    await secondContext.close()
  }
})

test('a Manager approves an Employee room booking requiring approval', async ({ page, browser }) => {
  await signIn(page, 'emp1@wbp.com', 'employee')
  await searchTomorrow(page, '1')
  const room = page.getByLabel('Room name')
  const largeRoom = room.getByRole('option', { name: /\b(?:1[1-9]|[2-9]\d|\d{3,}) people$/ }).first()
  await expect(largeRoom).toBeAttached()
  const selectedRoom = await largeRoom.getAttribute('value')
  if (!selectedRoom) throw new Error('Expected a seeded room above the approval threshold.')
  await room.selectOption(selectedRoom)
  await page.getByRole('button', { name: 'Search availability' }).click()
  await page.getByRole('region', { name: 'Availability results' }).getByRole('link', { name: /^Book / }).click()
  await page.getByRole('button', { name: 'Confirm booking' }).click()
  await expect(page.getByRole('heading', { name: 'Booking details' })).toBeVisible()
  await expect(page.getByText('Pending', { exact: true }).first()).toBeVisible()

  const managerContext = await browser.newContext({ baseURL: new URL(page.url()).origin })
  try {
    const manager = await managerContext.newPage()
    await signIn(manager, 'man111@wbp.com', 'employee')
    await manager.getByRole('link', { name: 'Booking approvals' }).click()
    await manager.getByRole('button', { name: 'Approve', exact: true }).click()
    await expect(manager.getByRole('heading', { name: 'No pending approval requests' })).toBeVisible()

    await page.reload()
    await expect(page.getByText('Approved', { exact: true }).first()).toBeVisible()
  } finally {
    await managerContext.close()
  }
})

test('an Admin creates a room and finds it after reloading', async ({ page }) => {
  await signIn(page, 'admin1@wbp.com', 'admin')
  await page.goto('/admin/resources')
  await page.getByRole('button', { name: 'Add resource' }).click()
  const form = page.locator('form').filter({ has: page.getByRole('heading', { name: 'Add resource' }) })
  const resourceName = 'Playwright Test Room'
  await form.getByLabel('Resource name').fill(resourceName)
  await form.getByLabel('Resource type').selectOption('1')
  await form.getByLabel('Capacity').fill('6')
  await form.getByLabel('Floor', { exact: true }).selectOption({ index: 0 })
  await form.getByRole('button', { name: 'Save resource' }).click()

  const resourceRow = page.getByRole('row').filter({ hasText: resourceName })
  await expect(resourceRow).toBeVisible()
  await page.reload()
  await expect(resourceRow).toContainText('Active')
})
