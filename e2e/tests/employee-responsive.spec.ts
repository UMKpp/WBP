import { expect, test } from '@playwright/test'

test.use({ timezoneId: 'UTC' })

for (const width of [375, 390, 768, 1024, 1440]) {
  test(`employee booking pages fit a ${width}px viewport`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    const start = new Date(Date.now() + 24 * 3600_000)
    start.setUTCHours(9, 0, 0, 0)
    const end = new Date(start.getTime() + 3600_000).toISOString()
    await page.addInitScript(({ start, end }) => {
      const originalFetch = window.fetch
      const resource = { id: 'desk-1', name: 'Window Desk', type: 2, capacity: 1, officeId: 'office', floorId: 'floor',
        amenities: [{ id: 'monitor', name: 'Monitor' }] }
      const booking = { id: 'example-booking', resourceId: resource.id, resourceName: resource.name,
        startTimeUtc: start, endTimeUtc: end, status: 2 }
      const pageResult = (items: unknown[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length })
      window.fetch = (input, options) => {
        const url = new URL(String(input), location.origin)
        const path = url.pathname.replace('/api/v1/', '')
        const json = (data: unknown) => Promise.resolve(Response.json(data))
        if (path === 'auth/refresh') {
          const payload = btoa(JSON.stringify({ sub: 'employee-layout', role: 'Employee', exp: Date.now() / 1000 + 900 }))
          return json({ accessToken: `header.${payload}.test`, expiresInSeconds: 900 })
        }
        if (path === 'offices') return json(pageResult([{ id: 'office', name: 'Colombo' }]))
        if (path === 'amenities') return json(pageResult(resource.amenities))
        if (path === 'availability') return json([{ resource, slots: [
          { startTimeUtc: start, endTimeUtc: end, isAvailable: true },
          { startTimeUtc: end, endTimeUtc: new Date(Date.parse(end) + 3600_000).toISOString(), isAvailable: false },
        ] }])
        if (path === 'resources') return json(pageResult([resource]))
        if (path === 'resources/desk-1') return json(resource)
        if (path === 'bookings') return json(pageResult([booking]))
        if (path === 'bookings/history') return json(pageResult([]))
        if (path === 'bookings/example-booking') return json(booking)
        if (path === 'bookings/example-booking/audit') return json(pageResult([
          { id: 'log', action: 'Created', changedByUserId: 'employee-layout', changedAtUtc: start,
            previousValues: null, newValues: null },
        ]))
        if (path === 'notifications') return json(pageResult([
          { id: 'notice', bookingId: booking.id, message: 'Your booking was approved.', createdAtUtc: start, isRead: false },
        ]))
        return originalFetch(input, options)
      }
    }, { start: start.toISOString(), end })

    async function expectPage(title: string) {
      await expect(page.getByRole('heading', { level: 1, name: title })).toBeVisible()
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
    }

    await page.goto('/dashboard/employee')
    await expect(page.getByRole('link', { name: 'Window Desk' })).toBeVisible()
    await expectPage('Dashboard')
    if (width < 992) await page.getByRole('button', { name: 'Open navigation' }).click()
    await page.getByRole('navigation', { name: 'Workspace navigation' }).getByRole('link', { name: 'Find a workspace' }).click()
    await page.getByLabel('Resource type').selectOption('2')
    await page.getByRole('button', { name: 'Search availability' }).click()
    await expect(page.getByText('Unavailable', { exact: true })).toBeVisible()
    await expectPage('Find a workspace')
    await page.getByRole('link', { name: 'Book Window Desk' }).click()
    await expectPage('Book a workspace')
    await expect(page.getByRole('button', { name: 'Confirm booking' })).toBeVisible()

    await page.goto('/bookings')
    await expectPage('My bookings')
    await page.getByRole('link', { name: 'Window Desk' }).click()
    await expect(page.getByText('Created', { exact: true })).toBeVisible()
    await expectPage('Booking details')
    await page.getByRole('link', { name: 'Edit booking' }).click()
    await expectPage('Edit booking')
    await page.goto('/bookings/history')
    await expectPage('Booking history')
    await expect(page.getByLabel('Status')).toBeVisible()
    await page.goto('/calendar')
    await page.getByLabel('Date', { exact: true }).fill(start.toISOString().slice(0, 10))
    await expect(page.getByText('Approved', { exact: true })).toBeVisible()
    await expectPage('Booking calendar')
    await page.goto('/notifications')
    await expect(page.getByText('Your booking was approved.')).toBeVisible()
    await expectPage('Notifications')
  })
}
