import { t, useLanguage } from '../i18n/i18n.js'
import { setTheme, useTheme } from '../styles/themePreference.js'

export function ThemeSelector() {
  useLanguage()
  const theme = useTheme()

  return (
    <select className="theme-selector" aria-label={t('Theme')} value={theme}
      onChange={event => setTheme(event.target.value)}>
      <option value="light">{t('Light')}</option>
      <option value="dark">{t('Dark')}</option>
      <option value="system">{t('System')}</option>
    </select>
  )
}
