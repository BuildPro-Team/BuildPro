import { LANGUAGES, setLanguage, t, useLanguage } from './i18n.js'

// Accessible two-option switch: each option is labelled in its own language and exposes its pressed state.
export function LanguageSwitcher({ className = '' }) {
  const language = useLanguage()
  return (
    <div className={`language-switcher ${className}`.trim()} role="group" aria-label={t('Language')}>
      {Object.entries(LANGUAGES).map(([code, { name }]) => (
        <button key={code} type="button" lang={code} className="language-switcher__option"
          aria-pressed={language === code} onClick={() => setLanguage(code)}>{name}</button>
      ))}
    </div>
  )
}
