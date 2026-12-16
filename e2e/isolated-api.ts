import { spawn, spawnSync } from 'node:child_process'
import { once } from 'node:events'
import { mkdtemp, rm } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { randomBytes } from 'node:crypto'
import { fileURLToPath } from 'node:url'
import { setTimeout as delay } from 'node:timers/promises'

export default async function startIsolatedApi() {
  const directory = await mkdtemp(join(tmpdir(), 'wbp-playwright-'))
  const project = fileURLToPath(new URL('../backend/src/WBP.API/', import.meta.url))
  const apiOutput = join(directory, 'api')
  const apiDll = join(apiOutput, 'WBP.API.dll')
  const password = `Aa1!${randomBytes(12).toString('hex')}`
  const apiAddress = 'http://127.0.0.1:17093'
  const environment = {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: 'Development',
    DOTNET_ENVIRONMENT: 'Development',
    ASPNETCORE_HTTPS_PORT: '',
    Logging__LogLevel__Default: 'Warning',
    Logging__EventLog__LogLevel__Default: 'None',
    ConnectionStrings__DefaultConnection: `Data Source=${join(directory, 'playwright.db')}`,
    Jwt__Issuer: 'wbp-playwright',
    Jwt__Audience: 'wbp-playwright-client',
    Jwt__SigningKey: randomBytes(32).toString('hex'),
    Cors__AllowedOrigins__0: 'http://127.0.0.1:14173',
    DemoUsers__Admin__Password: password,
    DemoUsers__Manager__Password: password,
    DemoUsers__Employee1__Password: password,
    DemoUsers__Employee2__Password: password,
  }
  let api: ReturnType<typeof spawn> | undefined

  async function cleanup() {
    if (api?.pid && api.exitCode === null && api.signalCode === null) {
      const exited = once(api, 'exit')
      api.kill()
      await exited
    }
    await rm(directory, { recursive: true, force: true })
  }

  try {
    const existingServer = await fetch(`${apiAddress}/health`, { signal: AbortSignal.timeout(1000) }).catch(() => null)
    if (existingServer) throw new Error('Port 17093 is already serving an API. Stop that instance before running Playwright.')
    const build = spawnSync('dotnet', ['build', '--no-restore', '--output', apiOutput], {
      cwd: project, stdio: 'inherit', timeout: 120_000,
    })
    if (build.status !== 0) throw build.error ?? new Error('Could not build the isolated Playwright API.')
    const seed = spawnSync('dotnet', [apiDll, '--seed-demo'], {
      cwd: project, env: environment, stdio: 'inherit', timeout: 60_000,
    })
    if (seed.status !== 0) throw seed.error ?? new Error('Could not seed the temporary Playwright database.')

    api = spawn('dotnet', [apiDll, '--urls', apiAddress], { cwd: project, env: environment, stdio: 'inherit' })
    for (let attempt = 0; attempt < 100; attempt++) {
      if (!api.pid || api.exitCode !== null) break
      const health = await fetch(`${apiAddress}/health`, { signal: AbortSignal.timeout(1000) }).catch(() => null)
      if (health?.ok) {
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

