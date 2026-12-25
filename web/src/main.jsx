import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './app/App.jsx'
import { applyDocumentLanguage } from './i18n/i18n.js'
import './styles/fonts.css'
import './styles/tokens.css'
import './styles/global.css'

// Set lang/dir before the first paint; App re-renders (without remounting) on language change.
applyDocumentLanguage()

createRoot(document.getElementById('root')).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
