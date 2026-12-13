import { expect, test } from '@playwright/test'
import { randomUUID } from 'node:crypto'

const password = process.env.WBP_TEST_ADMIN_PASSWORD
const apiUrl = process.env.VITE_API_URL || 'https://localhost:7093'

test('Admin creates, edits and deactivates a resource against the HTTPS backend', async ({ page, request }) => {
  test.skip(!password, 'Set WBP_TEST_ADMIN_PASSWORD to the seeded Admin password.')
  await page.goto('/login')
  await page.getByLabel('Email address').fill('admin@wbp.example')
  await page.getByLabel('Password', { exact: true }).fill(password!)
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Admin dashboard' })).toBeVisible()
  await page.getByRole('navigation', { name: 'Administration shortcuts' }).getByRole('link', { name: 'Resources' }).click()
  await page.getByRole('button', { name: 'Add resource', exact: true }).click()
  const form = page.locator('form')
  const name = `Admin Test ${randomUUID().slice(0, 8)}`
  await form.getByLabel('Resource name').fill(name)
  await form.getByLabel('Resource type').selectOption('1')
  await form.getByLabel('Capacity').fill('12')
  await form.getByLabel('Floor', { exact: true }).selectOption({ label: 'Colombo — floor 1' })
  await form.getByLabel('Monitor', { exact: true }).check()
  const created = page.waitForResponse(response => response.url() === `${apiUrl}/api/v1/resources` &&
    response.request().method() === 'POST')
  await form.getByRole('button', { name: 'Save resource' }).click()
  const response = await created
  expect(response.status()).toBe(201)
  const resource = await response.json()
  expect(resource).toMatchObject({ name, capacity: 12, type: 1, isActive: true, amenities: [expect.objectContaining({ name: 'Monitor' })] })
  await page.getByLabel('Search resources').fill(name)
  const row = page.getByRole('row').filter({ hasText: name })
  await expect(row.getByText('Active', { exact: true })).toBeVisible()
  await row.getByRole('button', { name: `Edit ${name}` }).click()
  await form.getByLabel('Capacity').fill('15')
  await form.getByRole('button', { name: 'Save resource' }).click()
  await expect(row.getByText('Room · Capacity 15', { exact: true })).toBeVisible()
  await row.getByRole('button', { name: 'Deactivate', exact: true }).click()
  await page.getByLabel('Active status').selectOption('false')
  await expect(row.getByText('Inactive', { exact: true })).toBeVisible()

  const account = await request.post(`${apiUrl}/api/v1/auth/login`, {
    headers: { 'X-WBP-CSRF': '1' }, data: { email: 'admin@wbp.example', password },
  })
  expect(account.status()).toBe(200)
  const { accessToken } = await account.json()
  const saved = await request.get(`${apiUrl}/api/v1/resources/${resource.id}`, { headers: { Authorization: `Bearer ${accessToken}` } })
  expect(saved.status()).toBe(200)
  expect(await saved.json()).toMatchObject({ name, capacity: 15, isActive: false })
})
