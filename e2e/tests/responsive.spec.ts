import { expect, test } from '@playwright/test'

for (const width of [375, 390, 768, 1024, 1440]) {
  test(`phase 6.1 pages fit a ${width}px viewport`, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    await page.addInitScript(() => {
      const realFetch = window.fetch
      let signedIn = false
      window.fetch = (input, options) => {
        const url = new URL(String(input), location.origin)
        if (!url.pathname.startsWith('/api/v1/auth/')) return realFetch(input, options)
        if (url.pathname.endsWith('/logout')) {
          signedIn = false
          return Promise.resolve(new Response(null, { status: 204 }))
        }
        if (url.pathname.endsWith('/login')) signedIn = true
        if (!signedIn) return Promise.resolve(Response.json({ title: 'No active session' }, { status: 401 }))
        const payload = btoa(JSON.stringify({ sub: 'layout-user', name: 'Layout User', role: 'Admin', exp: Date.now() / 1000 + 900 }))
        return Promise.resolve(Response.json({ accessToken: `header.${payload}.test`, expiresInSeconds: 900 }))
      }
    })
    async function expectPage(title: string) {
      await expect(page.getByRole('heading', { level: 1, name: title })).toBeVisible()
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width)
    }

    await page.goto('/')
    await expectPage('Workspace Booking Platform')
    await page.getByRole('link', { name: 'Create new account' }).click()
    await expectPage('Create an account')
    await expect(page.getByRole('link', { name: 'WBP home' })).toHaveAttribute('href', '/')
    await page.getByRole('link', { name: 'Sign in', exact: true }).last().click()
    await expectPage('Sign in')
    await page.getByLabel('Email address').fill('layout@wbp.example')
    await page.getByLabel('Password').fill('Layout1!')
    await page.getByRole('button', { name: 'Sign in', exact: true }).click()
    await expectPage('Admin dashboard')

    const navigation = page.getByRole('navigation', { name: 'Workspace navigation' })
    async function selectNavigation(label: string) {
      if (width < 992) {
        const toggle = page.getByRole('button', { name: 'Open navigation' })
        await expect(toggle).toHaveAttribute('aria-expanded', 'false')
        await toggle.click()
        await expect(page.getByRole('button', { name: 'Close navigation' })).toHaveAttribute('aria-expanded', 'true')
      }
      await navigation.getByRole('link', { name: label }).click()
    }

    await selectNavigation('Team workspace')
    await expectPage('Manager dashboard')
    await selectNavigation('Employee dashboard')
    await expectPage('Employee dashboard')
    await expect(page.getByText(/Local time/)).toHaveCount(0)
    await page.getByRole('link', { name: 'WBP dashboard' }).click()
    await expectPage('Admin dashboard')
    await page.getByRole('link', { name: 'Hello Layout!' }).click()
    await expectPage('Change password')
    await expect(page.getByRole('button', { name: 'Save password' })).toBeVisible()
    await page.evaluate(() => {
      history.pushState({}, '', '/forbidden')
      dispatchEvent(new PopStateEvent('popstate'))
    })
    await expectPage('Access denied')
    if (width < 992) await page.getByRole('button', { name: 'Open navigation' }).click()
    await navigation.getByRole('button', { name: 'Log out' }).click()
    await expectPage('Sign in')
    await page.goto('/page-that-does-not-exist')
    await expectPage('Page not found')
  })
}
