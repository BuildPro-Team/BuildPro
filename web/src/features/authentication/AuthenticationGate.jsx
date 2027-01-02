import { useEffect, useRef, useState } from 'react'
import { validateCredentials } from './authApi.js'
import { useAuthSession } from './useAuthSession.js'
import { GoldMark } from '../../components/BrandTile.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { ArchitecturalImage } from '../../components/ArchitecturalImage.jsx'
import { LanguageSwitcher } from '../../i18n/LanguageSwitcher.jsx'
import { ThemeSelector } from '../../components/ThemeSelector.jsx'
import './authentication.css'
import { t } from '../../i18n/i18n.js'

function Brand() {
  return <span className="auth-brand">
    <GoldMark />
    <span className="auth-brand__text">
      <strong>{t("BuildPro")}</strong>
      <span>{t("Construction procurement")}</span>
    </span>
  </span>
}

export function AuthenticationGate({ children }) {
  const auth = useAuthSession()
  if (auth.status === 'authenticated') return children(auth)
  return (
    <div className="auth-page">
      {/* Phones and tablets: a compact brand bar keeps the language switch above the form. */}
      <header className="auth-mobile-bar">
        <Brand />
        <div className="auth-preferences"><ThemeSelector /><LanguageSwitcher className="auth-language" /></div>
      </header>
      <main className="auth-layout">
        {/* The sign-in panel leads the DOM so phones reach it without scrolling; the desktop grid places it on the end side. */}
        <section className="auth-panel" aria-label={t("Account access")}>
          {auth.status === 'checking' ? <div className="auth-card" role="status"><h1 className="auth-title">{t("Checking your session")}</h1><p>{t("Please wait…")}</p></div>
            : auth.status === 'unavailable' ? <div className="auth-card"><h1 className="auth-title">{t("We couldn’t confirm your session")}</h1><p role="alert">{t(auth.error.message)}</p><p>{t("Your saved session has been kept. Try again when you’re connected.")}</p><button className="auth-primary" onClick={auth.retry}>{t("Try again")}</button><button className="auth-secondary" onClick={auth.logout}>{t("Sign out on this device")}</button></div>
              : <LoginForm auth={auth} />}
        </section>
        <section className="auth-brand-panel" aria-label={t("BuildPro")}>
          {/* Signed-in visitors pass through "checking"; defer the image so they never download it. The panel keeps its size. */}
          {auth.status !== 'checking' && <ArchitecturalImage name="loginTower" className="auth-brand-panel__photo"
            sizes="(max-width: 1023px) 100vw, 58vw" priority />}
          <span className="auth-brand-panel__scrim" aria-hidden="true" />
          <div className="auth-brand-panel__top">
            <Brand />
            <div className="auth-preferences"><ThemeSelector /><LanguageSwitcher className="auth-language auth-language--panel" /></div>
          </div>
          <div className="auth-brand-panel__intro">
            <p className="auth-brand-panel__eyebrow">{t("Project & Material Operations")}</p>
            <p className="auth-brand-panel__headline">{t("Build smarter. Deliver better.")}</p>
            <p className="auth-brand-panel__description">{t("One connected workspace for construction procurement. Coordinate material requests, approvals, supplier quotations, purchase orders, and site receiving in one place.")}</p>
            <div className="auth-lifecycle">
              <p className="auth-lifecycle__title" id="auth-lifecycle-title">{t("Connected Procurement Lifecycle")}</p>
              <ol className="auth-lifecycle__steps" aria-labelledby="auth-lifecycle-title">
                {lifecycle.map(([key, title, text]) => <li key={key}>
                  <span className="auth-lifecycle__name"><span className="auth-lifecycle__dot" aria-hidden="true" />{title()}</span>
                  <span className="auth-lifecycle__text">{text()}</span>
                </li>)}
              </ol>
            </div>
          </div>
          <div className="auth-brand-panel__footer">
            <span>{t("Built for Project Teams & Suppliers")}</span>
            <span className="auth-brand-panel__mono">{t("LTR · RTL Ready")}</span>
          </div>
        </section>
      </main>
    </div>
  )
}

// Literal t() calls keep every lifecycle stage covered by the translation completeness test.
const lifecycle = [
  ['requisition', () => t('Requisition'), () => t('Material requests & approvals')],
  ['sourcing', () => t('Sourcing'), () => t('RFQs & supplier quotations')],
  ['fulfillment', () => t('Fulfillment'), () => t('Purchase orders & receiving')],
]

function LoginForm({ auth }) {
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [visible, setVisible] = useState(false)
  const [errors, setErrors] = useState({})
  const [now, setNow] = useState(Date.now)
  const remaining = Math.max(0, Math.ceil(((auth.retryAt ?? 0) - now) / 1000))
  const emailRef = useRef(null)
  const passwordRef = useRef(null)
  const errorRef = useRef(null)
  useEffect(() => { if (!auth.retryAt) return; const timer = setInterval(() => setNow(Date.now()), 1000); return () => clearInterval(timer) }, [auth.retryAt])
  useEffect(() => { if (auth.error && !auth.logoutPending) errorRef.current?.focus() }, [auth.error, auth.logoutPending])
  function updateField(field, value) {
    if (field === 'email') setEmail(value)
    else setPassword(value)
    setErrors(previous => previous[field] ? { ...previous, [field]: validateCredentials(field === 'email' ? value : email, field === 'password' ? value : password)[field] } : previous)
  }
  async function submit(event) {
    event.preventDefault()
    if (auth.pending || remaining) return
    const next = validateCredentials(email, password)
    setErrors(next)
    if (Object.keys(next).length) { (next.email ? emailRef : passwordRef).current?.focus(); return }
    if (await auth.login(email, password)) setPassword('')
  }
  return (
    <div className="auth-card">
      <header className="auth-card__header">
        <h1 className="auth-title" id="login-title">{t("Sign in to your workspace")}</h1>
        <p>{t("Use your BuildPro account credentials to access your assigned projects and procurement queues.")}</p>
      </header>
      {auth.logoutPending && <div className="auth-notice" role="alert"><strong>{t("Sign-out is not yet confirmed.")}</strong><p>{t("Your private workspace is hidden, but the server session may still be active. Retry sign-out when connected, or sign in explicitly.")}</p><button className="auth-secondary" disabled={auth.pending} onClick={auth.logout}>{t("Retry sign-out")}</button></div>}
      {auth.error && !auth.logoutPending && <div className="auth-error" role="alert" tabIndex={-1} ref={errorRef}><Symbol name="error" size={18} className="auth-error__icon" /><p>{t(auth.error.message)}</p></div>}
      <form onSubmit={submit} noValidate aria-busy={auth.pending} aria-labelledby="login-title">
        <div className="auth-field">
          <label htmlFor="login-email">{t("Email address")}</label>
          <div className="auth-input">
            <Symbol name="mail" size={20} className="auth-input__icon" />
            <input ref={emailRef} id="login-email" name="email" type="email" inputMode="email" autoComplete="username" autoCapitalize="none" spellCheck={false} maxLength={254} required value={email} placeholder={t("name@company.com")} disabled={auth.pending} onChange={event => updateField('email', event.target.value)} aria-invalid={Boolean(errors.email)} aria-describedby={errors.email ? 'email-error' : undefined} />
          </div>
          {errors.email && <p id="email-error" className="auth-field-error">{t(errors.email)}</p>}
        </div>
        <div className="auth-field">
          <label htmlFor="login-password">{t("Password")}</label>
          <div className="auth-input auth-password">
            <Symbol name="lock" size={20} className="auth-input__icon" />
            <input ref={passwordRef} id="login-password" name="password" type={visible ? 'text' : 'password'} autoComplete="current-password" required maxLength={1024} value={password} placeholder={t("Enter your password")} disabled={auth.pending} onChange={event => updateField('password', event.target.value)} aria-invalid={Boolean(errors.password)} aria-describedby={errors.password ? 'password-error' : undefined} />
            <button type="button" disabled={auth.pending} aria-label={visible ? t('Hide password') : t('Show password')} aria-controls="login-password" aria-pressed={visible} onClick={() => setVisible(value => !value)}><Symbol name={visible ? 'visibilityOff' : 'visibility'} size={18} /><span className="sr-only">{visible ? t('Hide') : t('Show')}</span></button>
          </div>
          {errors.password && <p id="password-error" className="auth-field-error">{t(errors.password)}</p>}
        </div>
        <button className="auth-primary auth-submit" type="submit" disabled={auth.pending || remaining > 0}>
          <span>{auth.pending ? t('Please wait…') : remaining > 0 ? t('Try again in {seconds}s', { seconds: remaining }) : t('Sign in')}</span>
          <Symbol name="arrowForward" size={18} />
        </button>
      </form>
      <p className="auth-help">{t("Need workspace access or role permissions? Contact your organization administrator.")}</p>
    </div>
  )
}
