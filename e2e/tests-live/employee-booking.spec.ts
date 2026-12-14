import { expect, test } from '@playwright/test'
import { randomUUID } from 'node:crypto'

test.use({ timezoneId: 'Asia/Colombo' })

test('employee searches, books, handles a recurring conflict, edits and cancels through the HTTPS API', async ({ page }) => {
  const email = `employee-${randomUUID()}@wbp.example`
  const password = `Wbp1!${randomUUID().slice(0, 7)}`
  await page.goto('/register')
  await page.getByLabel('Full name').fill('Employee Booking Test')
  await page.getByLabel('Email address').fill(email)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByLabel('Confirm password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByText('Your account is ready. Sign in to continue.')).toBeVisible()
  await page.getByLabel('Email address').fill(email)
  await page.getByLabel('Password', { exact: true }).fill(password)
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible()

  async function findDesk() {
    await page.getByRole('navigation', { name: 'Workspace navigation' }).getByRole('link', { name: 'Find a workspace' }).click()
    await page.getByLabel('Office', { exact: true }).selectOption({ label: 'Colombo' })
    await page.getByLabel('Resource type').selectOption({ label: 'Desk' })
    await page.getByLabel('Capacity needed').selectOption('1')
    await page.getByLabel('Start time', { exact: true }).fill('04:00')
    await page.getByLabel('Monitor', { exact: true }).check()
    await page.getByRole('button', { name: 'Search availability' }).click()
    await page.getByRole('link', { name: 'Book COL1F01' }).first().click()
    await expect(page.getByRole('heading', { name: 'Book a workspace' })).toBeVisible()
  }

  await findDesk()
  const start = await page.getByLabel('Start date and time').inputValue()
  const end = await page.getByLabel('End date and time').inputValue()
  await page.getByRole('button', { name: 'Confirm booking' }).click()
  await expect(page.getByText('Booking created.')).toBeVisible()
  await expect(page.getByText('Approved', { exact: true })).toBeVisible()
  const bookingUrl = page.url()
  await expect(page.getByText('Created', { exact: true })).toBeVisible()

  await findDesk()
  await page.getByLabel('Start date and time').fill(start)
  await page.getByLabel('End date and time').fill(end)
  await page.getByRole('radio', { name: 'Repeat weekly' }).check()
  await page.getByLabel('Number of weeks').selectOption('2')
  await page.getByRole('button', { name: 'Confirm booking' }).click()
  await expect(page.getByRole('heading', { name: 'Recurring booking results' })).toBeVisible()
  await expect(page.getByText('1 of 2 occurrences booked.')).toBeVisible()
  await expect(page.getByText('Conflict', { exact: true })).toBeVisible()
  await page.getByRole('link', { name: 'View booking', exact: true }).click()
  await page.getByRole('button', { name: 'Cancel booking' }).click()
  await page.getByRole('button', { name: 'Confirm cancellation' }).click()
  await expect(page.getByText('Booking cancelled.')).toBeVisible()

  await page.goto(bookingUrl)
  await page.getByRole('link', { name: 'Edit booking' }).click()
  await page.getByLabel('Start date and time').fill(`${start.slice(0, 10)}T04:30`)
  await page.getByRole('button', { name: 'Save changes' }).click()
  await expect(page.getByText('Booking updated.')).toBeVisible()
  await expect(page.getByText('Updated', { exact: true })).toBeVisible()

  await page.getByRole('link', { name: 'Booking calendar', exact: true }).click()
  await page.getByLabel('Date', { exact: true }).fill(start.slice(0, 10))
  await page.getByRole('link', { name: 'COL1F01', exact: true }).click()
  await page.getByRole('button', { name: 'Cancel booking' }).click()
  await expect(page.getByRole('button', { name: 'Keep booking' })).toBeVisible()
  await page.getByRole('button', { name: 'Confirm cancellation' }).click()
  await expect(page.getByText('Booking cancelled.')).toBeVisible()

  await page.goto('/bookings/history')
  await page.getByLabel('Status', { exact: true }).selectOption({ label: 'Cancelled' })
  await expect(page.getByRole('link', { name: 'COL1F01', exact: true })).toHaveCount(2)
  await page.getByRole('link', { name: 'Notifications', exact: true }).click()
  const cancellation = page.getByRole('listitem').filter({ hasText: 'Your booking was cancelled.' }).first()
  await expect(cancellation.getByText('Unread', { exact: true })).toBeVisible()
  await cancellation.getByRole('button', { name: 'Mark as read' }).click()
  await expect(cancellation.getByText('Read', { exact: true })).toBeVisible()
})
