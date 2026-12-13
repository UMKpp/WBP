import { expect, test } from '@playwright/test'

for (const width of [375, 390, 768, 1024, 1440]) {
  test(`manager pages fit a ${width}px viewport`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    await page.addInitScript(() => {
      const originalFetch = window.fetch
      window.fetch = (input, options) => {
        const url = new URL(String(input), location.origin)
        if (url.pathname.endsWith('/auth/refresh')) {
          const payload = btoa(JSON.stringify({ sub: 'manager-layout', role: 'Manager', exp: Date.now() / 1000 + 900 }))
          return Promise.resolve(Response.json({ accessToken: `header.${payload}.test`, expiresInSeconds: 900 }))
        }
        if (url.pathname.endsWith('/manager/bookings')) {
          const status = url.searchParams.get('status') === '2' ? 2 : 1
          const booking = { id: 'example-booking', resourceId: 'room', resourceName: 'Lotus Meeting Room',
            startTimeUtc: new Date(Date.now() + 3600_000).toISOString(),
            endTimeUtc: new Date(Date.now() + 7200_000).toISOString(), status }
          return Promise.resolve(Response.json({
            items: [{ booking, userId: 'employee', fullName: 'Example Employee', teamId: 'development' }],
            page: 1, pageSize: 20, totalCount: 1,
          }))
        }
        return originalFetch(input, options)
      }
    })

    async function verifyLayout(title: string) {
      await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
    }

    await page.goto('/dashboard/manager')
    await expect(page.getByRole('heading', { name: 'Pending approval requests' })).toBeVisible()
    await expect(page.getByText('Example Employee').first()).toBeVisible()
    await verifyLayout('Manager dashboard')
    await page.getByRole('link', { name: 'View team bookings', exact: true }).click()
    await page.getByLabel('Status', { exact: true }).selectOption('2')
    await expect(page.getByRole('listitem').getByText('Approved', { exact: true })).toBeVisible()
    await verifyLayout('Team bookings')
    await page.getByRole('link', { name: 'Review approvals', exact: true }).click()
    await page.getByRole('button', { name: 'Approve', exact: true }).click()
    await expect(page.getByLabel('Reason (optional)')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Confirm approve' })).toBeVisible()
    await verifyLayout('Booking approvals')
  })
}
