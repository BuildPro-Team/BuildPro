import { preview } from 'vite'

export default async function startPreviewServer() {
  const server = await preview({
    configLoader: 'runner',
    logLevel: 'warn',
    preview: {
      host: '127.0.0.1',
      port: 5181,
      strictPort: true,
    },
  })

  return async () => {
    await server.close()
  }
}
