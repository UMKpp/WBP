import { expect, test } from '@playwright/test'

for (const width of [375, 390, 768, 1024, 1440]) {
  test(`Admin pages fit a ${width}px viewport`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    await page.addInitScript(() => {
      const originalFetch = window.fetch
      const office = { id: 'office', name: 'Colombo', location: 'Colombo 01' }
      const amenity = { id: 'monitor', name: 'Monitor' }
      const lists: Record<string, unknown[]> = {
        offices: [office], floors: [{ id: 'floor', officeId: office.id, floorNumber: 1 }],
        amenities: [amenity], teams: [{ id: 'team', name: 'Development', managerId: null }],
        users: [{ id: 'admin', fullName: 'Administrator', email: 'admin@wbp.example', roles: ['Admin'], teamId: null }],
        resources: [{ id: 'room', name: 'Meeting Room', type: 1, capacity: 10, officeId: office.id, floorId: 'floor',
          isActive: true, amenities: [amenity] }],
        'admin/reports/utilization': [{ officeId: 'office', officeName: 'Colombo', type: 1, availableMinutes: 1000, bookedMinutes: 100 }],
        'admin/reports/most-booked-resources': [{ resourceId: 'room', resourceName: 'Meeting Room', officeName: 'Colombo', type: 1, bookingCount: 2 }],
      }
      window.fetch = (input, options) => {
        const path = new URL(String(input), location.origin).pathname.replace('/api/v1/', '')
        const json = (body: unknown) => Promise.resolve(Response.json(body))
        if (path === 'auth/refresh') {
          const token = btoa(JSON.stringify({ sub: 'admin', role: 'Admin', exp: Date.now() / 1000 + 900 }))
          return json({ accessToken: `header.${token}.test`, expiresInSeconds: 900 })
        }
        if (path === 'booking-policy') return json({
          maximumRoomBookingDurationInMinutes: 240, maximumDeskBookingDurationInMinutes: 480,
          maximumDaysAheadToBook: 30, maximumActiveBookings: 5, approvalCapacityThreshold: 10,
        })
        if (Object.hasOwn(lists, path)) return json({ items: lists[path], page: 1, pageSize: 20, totalCount: lists[path].length })
        return originalFetch(input, options)
      }
    })
    async function fit(title: string, check?: string) {
      await expect(page.getByRole('heading', { name: title, level: 1 })).toBeVisible()
      if (check) await expect(page.getByRole('region', { name: check, exact: true })).toBeVisible()
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
    }
    await page.goto('/dashboard/admin')
    await expect(page.getByText('Active resources', { exact: true })).toBeVisible()
    await fit('Admin dashboard')
    for (const [path, title, table, add] of [
      ['offices', 'Offices', 'Offices', 'office'], ['floors', 'Floors', 'Floors', 'floor'],
      ['resources', 'Resources', 'Resources', 'resource'], ['amenities', 'Amenities', 'Amenities', 'amenity'],
    ]) {
      await page.goto(`/admin/${path}`)
      await fit(title, table)
      await page.getByRole('button', { name: `Add ${add}`, exact: true }).click()
      await expect(page.getByRole('button', { name: `Save ${add}`, exact: true })).toBeVisible()
      await fit(title)
    }
    await page.goto('/admin/users')
    await fit('Users and teams', 'Users')
    await page.getByRole('button', { name: 'Manage Administrator', exact: true }).click()
    await expect(page.getByLabel('New role')).toBeVisible()
    await fit('Users and teams', 'Teams')
    await page.goto('/admin/policy')
    await expect(page.getByRole('button', { name: 'Save policy' })).toBeVisible()
    await fit('Booking policy')
    await page.goto('/admin/reports')
    await expect(page.getByRole('heading', { name: 'Utilization by office' })).toBeVisible()
    await fit('Utilization reports', 'Most-booked resources')
  })
}
