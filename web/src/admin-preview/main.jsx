import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { applyDocumentLanguage } from '../i18n/i18n.js'
import { extendArabic } from '../i18n/ar.js'
import { previewArabic } from './ar.preview.js'
import { PreviewApp } from './PreviewApp.jsx'
import '../styles/fonts.css'
import '../styles/tokens.css'
import '../styles/global.css'

// Entry for web/admin-preview.html, which only the Vite dev server serves; production builds use index.html alone.
// The guard below refuses to render outside development on a loopback host. It restricts the preview; it is not,
// and must never become, an authorization mechanism (there is no flag, query string or stored value that unlocks it).
const loopback = ['localhost', '127.0.0.1', '[::1]'].includes(location.hostname)
const root = createRoot(document.getElementById('root'))
if (import.meta.env.DEV && loopback) {
  // The preview shell's own strings load with the preview only, so the production bundle never carries them.
  extendArabic(previewArabic)
  applyDocumentLanguage()
  root.render(<StrictMode><PreviewApp /></StrictMode>)
} else {
  root.render(<p style={{ padding: 24 }}>The Admin Design Preview is available only in local development.</p>)
}
