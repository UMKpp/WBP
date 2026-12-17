import { spawn, spawnSync } from 'node:child_process'
import type { ChildProcess } from 'node:child_process'
import { once } from 'node:events'
import { mkdtemp, rm } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { randomBytes } from 'node:crypto'
import { fileURLToPath } from 'node:url'
import { setTimeout as delay } from 'node:timers/promises'

export default async function startIsolatedApi() {
  // Keep the test database and build output in a fresh temporary directory.
  const testDirectory = await mkdtemp(join(tmpdir(), 'wbp-playwright-'))
  const projectDirectory = fileURLToPath(new URL('../backend/src/WBP.API/', import.meta.url))
  const buildDirectory = join(testDirectory, 'api')
  const apiDll = join(buildDirectory, 'WBP.API.dll')
  const databasePath = join(testDirectory, 'playwright.db')
  const password = `Aa1!${randomBytes(12).toString('hex')}`
  const apiAddress = 'http://127.0.0.1:17093'
  const healthUrl = `${apiAddress}/health`
  const environment = {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: 'Development',
    DOTNET_ENVIRONMENT: 'Development',
    ASPNETCORE_HTTPS_PORT: '',
    Logging__LogLevel__Default: 'Warning',
    Logging__EventLog__LogLevel__Default: 'None',
    ConnectionStrings__DefaultConnection: `Data Source=${databasePath}`,
    Jwt__Issuer: 'wbp-playwright',
    Jwt__Audience: 'wbp-playwright-client',
    Jwt__SigningKey: randomBytes(32).toString('hex'),
    Cors__AllowedOrigins__0: 'http://127.0.0.1:14173',
    DemoUsers__Admin__Password: password,
    DemoUsers__Manager__Password: password,
    DemoUsers__Employee1__Password: password,
    DemoUsers__Employee2__Password: password,
  }
  let api: ChildProcess | undefined

  async function checkHealth() {
    try {
      return await fetch(healthUrl, { signal: AbortSignal.timeout(1000) })
    } catch {
      return null
    }
  }

  async function cleanup() {
    if (api && api.pid && api.exitCode === null && api.signalCode === null) {
      // Listen before stopping the API, then wait for it to release SQLite.
      const exited = once(api, 'exit')
      api.kill()
      await exited
    }
    await rm(testDirectory, { recursive: true, force: true })
  }

  try {
    if (await checkHealth()) {
      throw new Error('Port 17093 is already serving an API. Stop that instance before running Playwright.')
    }

    // Build the API before applying migrations and seeding the temporary database.
    const build = spawnSync('dotnet', ['build', '--no-restore', '--output', buildDirectory], {
      cwd: projectDirectory, stdio: 'inherit', timeout: 120_000,
    })
    if (build.error) throw build.error
    if (build.status !== 0) throw new Error('Could not build the isolated Playwright API.')
    const seed = spawnSync('dotnet', [apiDll, '--seed-demo'], {
      cwd: projectDirectory, env: environment, stdio: 'inherit', timeout: 60_000,
    })
    if (seed.error) throw seed.error
    if (seed.status !== 0) throw new Error('Could not seed the temporary Playwright database.')

    // Start the API and wait until it answers the health check.
    api = spawn('dotnet', [apiDll, '--urls', apiAddress], { cwd: projectDirectory, env: environment, stdio: 'inherit' })
    for (let attempt = 0; attempt < 100; attempt++) {
      if (!api.pid || api.exitCode !== null || api.signalCode !== null) break
      const health = await checkHealth()
      if (health && health.ok) {
        process.env.WBP_PLAYWRIGHT_PASSWORD = password
        return cleanup
      }
      await delay(200)
    }
    throw new Error('The isolated API did not start on port 17093.')
  } catch (error) {
    await cleanup()
    throw error
  }
}

