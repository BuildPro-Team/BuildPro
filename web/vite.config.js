import { readFileSync } from 'node:fs'
import { Agent } from 'node:https'
import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'

export default defineConfig(({ mode }) => {
  // Server-only settings; none use VITE_ or enter the client bundle.
  const env = { ...loadEnv(mode, process.cwd(), 'BUILDPRO_'), ...process.env }
  const certificate = env.BUILDPRO_WEB_TLS_CERT
  const key = env.BUILDPRO_WEB_TLS_KEY
  if (Boolean(certificate) !== Boolean(key)) throw new Error('Configure both Web TLS certificate and key paths.')
  const https = certificate ? { cert: readFileSync(certificate), key: readFileSync(key) } : undefined
  let proxy
  if (env.BUILDPRO_API_ORIGIN) {
    const target = new URL(env.BUILDPRO_API_ORIGIN)
    if (target.protocol !== 'https:' || target.username || target.password || target.search || target.hash || target.pathname !== '/') {
      throw new Error('The authentication proxy requires a trusted HTTPS API origin.')
    }
    proxy = { '/api': { target: target.origin, secure: true, changeOrigin: false,
      agent: new Agent(env.BUILDPRO_API_CA ? { ca: readFileSync(env.BUILDPRO_API_CA) } : {}) } }
  }
  // Preserve Host/Origin for the approved same-origin CSRF contract. TLS is verified
  // on both hops; no cookie rewriting, forwarded-header trust or insecure fallback.
  return {
    plugins: [react()],
    cacheDir: env.BUILDPRO_WEB_CACHE_DIR,
    build: { outDir: env.BUILDPRO_WEB_OUT_DIR ?? 'dist' },
    server: { https, proxy },
    preview: { https, proxy },
  }
})
