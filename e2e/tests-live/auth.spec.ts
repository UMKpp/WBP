import { expect, test } from '@playwright/test'
import { randomUUID } from 'node:crypto'

test('registers, signs in, restores the session across tabs, changes password and signs out over HTTPS', async ({ page, context }) => {
  const email = `frontend-${randomUUID()}@wbp.example`
  const oldPassword = `Wbp1!${randomUUID().slice(0, 7)}`
  const newPassword = `Wbp2!${randomUUID().slice(0, 7)}`
  const cookieName = '__Secure-WbpRefresh'
  function authResponse(path: string) {
    return page.waitForResponse(response => response.url().endsWith(`/api/v1/auth/${path}`) &&
      response.request().method() === 'POST')
  }

  await page.goto('/register')
  await page.getByLabel('Full name').fill('Frontend HTTPS Test')
  await page.getByLabel('Email address').fill(email)
  await page.getByLabel('Password', { exact: true }).fill(oldPassword)
  await page.getByLabel('Confirm password', { exact: true }).fill(oldPassword)
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByText('Your account is ready. Sign in to continue.')).toBeVisible()

  async function login(password: string) {
    await page.getByLabel('Email address').fill(email)
    await page.getByLabel('Password', { exact: true }).fill(password)
    const loginResponse = authResponse('login')
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    expect((await loginResponse).status()).toBe(200)
    await expect(page.getByRole('heading', { name: 'Employee dashboard' })).toBeVisible()
  }

  await login(oldPassword)
  const originalCookie = (await context.cookies()).find(cookie => cookie.name === cookieName)
  expect(originalCookie?.httpOnly).toBe(true)
  expect(originalCookie?.secure).toBe(true)
  expect(originalCookie?.sameSite).toBe('Strict')
  const secondTab = await context.newPage()
  const refreshed = authResponse('refresh')
  await Promise.all([page.reload(), secondTab.goto('/dashboard/employee')])
  expect((await refreshed).status()).toBe(200)
  await expect(page.getByRole('heading', { name: 'Employee dashboard' })).toBeVisible()
  await expect(secondTab.getByRole('heading', { name: 'Employee dashboard' })).toBeVisible()
  const rotatedCookie = (await context.cookies()).find(cookie => cookie.name === cookieName)
  expect(Boolean(rotatedCookie && rotatedCookie.value !== originalCookie?.value)).toBe(true)
  const persistedAuthEntries = await page.evaluate(() => [...Object.keys(localStorage), ...Object.keys(sessionStorage)])
  expect(persistedAuthEntries).toEqual([])

  await page.getByRole('navigation', { name: 'Workspace navigation' }).getByRole('link', { name: 'Change password' }).click()
  await page.getByLabel('Current password').fill(oldPassword)
  await page.getByLabel('New password', { exact: true }).fill(newPassword)
  await page.getByLabel('Confirm new password').fill(newPassword)
  const passwordChange = authResponse('change-password')
  await page.getByRole('button', { name: 'Save password' }).click()
  expect((await passwordChange).status()).toBe(204)
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  await expect(secondTab.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  await secondTab.close()

  await login(newPassword)
  const loggedOut = authResponse('logout')
  await page.getByRole('button', { name: 'Sign out' }).click()
  expect((await loggedOut).status()).toBe(204)
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  expect((await context.cookies()).some(cookie => cookie.name === cookieName)).toBe(false)
  await page.goto('/dashboard/employee')
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
})
