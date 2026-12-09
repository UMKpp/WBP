import { expect, test } from '@playwright/test'

test('opens the workspace booking home page', async ({ page }) => {
  await page.goto('/')
  await expect(
    page.getByRole('heading', { name: 'Workspace Booking Platform' }),
  ).toBeVisible()
})
