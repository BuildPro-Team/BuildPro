import { LANGUAGES, setLanguage, t, useLanguage } from './i18n.js'
import { Symbol } from '../components/Symbol.jsx'

// Short visible labels follow the "EN / العربية" design; each option's accessible name is the language's own name.
const shortNames = { en: 'EN' }

// Accessible two-option switch: each option is labelled in its own language and exposes its pressed state.
export function LanguageSwitcher({ className = '' }) {
  const language = useLanguage()
  return (
    <div className={`language-switcher ${className}`.trim()} role="group" aria-label={t('Language')}>
      <Symbol name="translate" size={16} className="language-switcher__icon" />
      {Object.entries(LANGUAGES).map(([code, { name }], index) => <span key={code} className="language-switcher__item">
        {index > 0 && <span className="language-switcher__divider" aria-hidden="true">/</span>}
        <button type="button" lang={code} className="language-switcher__option" aria-label={shortNames[code] ? name : undefined}
          aria-pressed={language === code} onClick={() => setLanguage(code)}>{shortNames[code] ?? name}</button>
      </span>)}
    </div>
  )
}
