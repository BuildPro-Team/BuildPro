import { stat } from 'node:fs/promises'
import { preview } from 'vite'

async function requirePrivateFile(name) {
  const value = process.env[name]
  if (!value) throw new Error(`Missing isolated live-test setting: ${name}.`)
  const info = await stat(value)
  if (!info.isFile() || (info.mode & 0o077) !== 0) throw new Error(`Live-test file is not owner-only: ${name}.`)
}

export default async function startLivePreview() {
  if (process.env.GITHUB_ACTIONS !== 'true') {
    throw new Error('The Material Catalog live fixture is restricted to GitHub Actions.')
  }
  await Promise.all([
    requirePrivateFile('BUILDPRO_LIVE_FIXTURE_FILE'),
    requirePrivateFile('BUILDPRO_LIVE_CA_FILE'),
    requirePrivateFile('BUILDPRO_WEB_TLS_CERT'),
    requirePrivateFile('BUILDPRO_WEB_TLS_KEY'),
  ])
  if (process.env.BUILDPRO_API_ORIGIN !== 'https://127.0.0.1:55518') {
    throw new Error('The live Web proxy must target the isolated HTTPS API.')
  }

  const server = await preview({
    logLevel: 'warn',
    preview: { host: 'localhost', port: 55519, strictPort: true },
  })
  return async () => { await server.close() }
}
