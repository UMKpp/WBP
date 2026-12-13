import { expect, test } from '@playwright/test'

const managerPassword = process.env.WBP_TEST_MANAGER_PASSWORD
const employeePassword = process.env.WBP_TEST_EMPLOYEE_PASSWORD
const apiUrl = process.env.VITE_API_URL || 'https://localhost:7093'

test('assigned manager approves and rejects real team requests and the employee receives notifications', async ({ page, request }) => {
  test.skip(!managerPassword || !employeePassword, 'Set the demo manager and employee passwords for the live manager test.')

  const login = await request.post(`${apiUrl}/api/v1/auth/login`, {
    headers: { 'X-WBP-CSRF': '1' },
    data: { email: 'employee1@wbp.example', password: employeePassword },
  })
  expect(login.status()).toBe(200)
  const { accessToken } = await login.json()
  const headers = { Authorization: `Bearer ${accessToken}` }
  const resource = await request.get(`${apiUrl}/api/v1/resources?search=Lotus&type=Room`, { headers })
  expect(resource.status()).toBe(200)
  const { items } = await resource.json()
  const roomId = items.find((item: { name: string }) => item.name === 'Lotus')?.id
  expect(roomId).toBeTruthy()
  const tomorrow = new Date(Date.now() + 24 * 3600_000)
  tomorrow.setUTCHours(9, 0, 0, 0)
  const created: string[] = []

  async function makeRequest(startTimeUtc: Date) {
    const response = await request.post(`${apiUrl}/api/v1/bookings`, {
      headers,
      data: { resourceId: roomId, startTimeUtc: startTimeUtc.toISOString(),
        endTimeUtc: new Date(startTimeUtc.getTime() + 3600_000).toISOString() },
    })
    expect(response.status()).toBe(201)
    const booking = await response.json()
    created.push(booking.id)
    expect(booking.status).toBe(1)
  }

  try {
    await makeRequest(tomorrow)
    await makeRequest(new Date(tomorrow.getTime() + 3600_000))
    await page.goto('/login')
    await page.getByLabel('Email address').fill('manager@wbp.example')
    await page.getByLabel('Password', { exact: true }).fill(managerPassword!)
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Manager dashboard' })).toBeVisible()
    await expect(page.getByText('Demo Employee One', { exact: true }).first()).toBeVisible()
    await page.getByRole('link', { name: 'Review approvals', exact: true }).click()
    const approvalRow = page.getByRole('listitem').filter({ hasText: 'Demo Employee One' })
    await expect(approvalRow).toHaveCount(2)
    await approvalRow.first().getByRole('button', { name: 'Approve', exact: true }).click()
    await page.getByLabel('Reason (optional)').fill('Approved for team planning.')
    await page.getByRole('button', { name: 'Confirm approve' }).click()
    await expect(page.getByText('Booking approved.')).toBeVisible()
    await expect(approvalRow).toHaveCount(1)
    await approvalRow.getByRole('button', { name: 'Reject', exact: true }).click()
    await page.getByLabel('Reason (optional)').fill('Team meeting rescheduled.')
    await page.getByRole('button', { name: 'Confirm reject' }).click()
    await expect(page.getByText('Booking rejected.')).toBeVisible()
    await expect(approvalRow).toHaveCount(0)

    await page.getByRole('link', { name: 'View team bookings', exact: true }).click()
    await page.getByLabel('Status', { exact: true }).selectOption('2')
    await expect(page.getByRole('listitem').getByText('Approved', { exact: true })).toBeVisible()
    await page.getByLabel('Status', { exact: true }).selectOption('3')
    await expect(page.getByRole('listitem').getByText('Rejected', { exact: true }).first()).toBeVisible()
    const notifications = await request.get(`${apiUrl}/api/v1/notifications`, { headers })
    expect(notifications.status()).toBe(200)
    const inbox = await notifications.json()
    expect(inbox.items).toEqual(expect.arrayContaining([
      expect.objectContaining({ message: 'Your booking was approved. Approved for team planning.' }),
      expect.objectContaining({ message: 'Your booking was rejected. Team meeting rescheduled.' }),
    ]))
  } finally {
    for (const id of created) await request.post(`${apiUrl}/api/v1/bookings/${id}/cancel`, { headers })
  }
})
