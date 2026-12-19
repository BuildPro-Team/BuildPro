import { useEffect, useRef, useState } from 'react'
import { validateCredentials } from './authApi.js'
import { useAuthSession } from './useAuthSession.js'
import { BrandMark, Icon } from '../../components/Icon.jsx'
import { Photo } from '../../components/Photo.jsx'
import { ThemeSelector } from '../../components/ThemeSelector.jsx'
import { LanguageSwitcher } from '../../i18n/LanguageSwitcher.jsx'
import './authentication.css'
import { t } from '../../i18n/i18n.js'

function ArchitecturalPattern() {
  return (
    <svg className="auth-context__pattern" viewBox="0 0 480 440" fill="none" aria-hidden="true" focusable="false">
      <g stroke="currentColor" strokeWidth="1">
        <path d="M32 408h416M72 408V208h112v200M184 408V96h144v312M328 408V160h104v248" />
        <path d="M72 256h112M72 304h112M72 352h112M112 208v200M144 208v200M184 144h144M184 192h144M184 240h144M184 288h144M184 336h144M184 384h144M232 96v312M280 96v312M328 208h104M328 256h104M328 304h104M328 352h104M376 160v248" />
        <path d="M48 208h-16v200h16M184 72V56h144v16M448 160h16v248h-16" strokeDasharray="4 6" />
      </g>
      <path d="M184 96h144" className="auth-context__pattern-accent" strokeWidth="2" />
    </svg>
  )
}

export function AuthenticationGate({ children }) {
  const auth = useAuthSession()
  if (auth.status === 'authenticated') return children(auth)
  return (
    <div className="auth-page">
      <header className="auth-header">
        <div className="auth-header__inner">
          <span className="auth-brand"><BrandMark /><strong>{t("BuildPro")}</strong></span>
          <span className="auth-header__tagline">{t("Construction Procurement Platform")}</span>
          <div className="appearance-controls">
            <ThemeSelector />
            <LanguageSwitcher className="auth-header__language" />
          </div>
        </div>
      </header>
      <main className="auth-main">
        <div className="auth-layout">
          {/* The sign-in panel leads the DOM so phones reach it without scrolling; desktop grid keeps it on the end side. */}
          <section className="auth-panel" aria-label={t("Account access")}>
            {auth.status === 'checking' ? <div className="auth-card" role="status"><h1 className="auth-title">{t("Checking your session")}</h1><p>{t("Please wait…")}</p></div>
              : auth.status === 'unavailable' ? <div className="auth-card"><h1 className="auth-title">{t("We couldn’t confirm your session")}</h1><p role="alert">{t(auth.error.message)}</p><p>{t("Your saved session has been kept. Try again when you’re connected.")}</p><button className="auth-primary" onClick={auth.retry}>{t("Try again")}</button><button className="auth-secondary" onClick={auth.logout}>{t("Sign out on this device")}</button></div>
                : <LoginForm auth={auth} />}
          </section>
          <section className="auth-context" aria-label={t("BuildPro")}>
            <ArchitecturalPattern />
            <div className="auth-context__intro">
              <span className="eyebrow auth-context__eyebrow"><span aria-hidden="true" />{t("Construction projects & procurement")}</span>
              <p className="auth-context__headline">{t("One connected workspace for construction project operations and procurement.")}</p>
              <p className="auth-context__description">{t("BuildPro brings construction managers, site engineers, procurement officers, and suppliers together to coordinate projects, manage materials, streamline purchasing workflows, and track orders through delivery.")}</p>
              <p className="auth-context__audience"><span>{t("Designed for")}</span>{t("Construction Managers · Site Engineers · Procurement Officers · Suppliers")}</p>
            </div>
            {/* Signed-in visitors pass through "checking"; defer the photo so they never download it. The box keeps its size. */}
            {auth.status === 'checking'
              ? <span className="auth-context__photo" aria-hidden="true" />
              : <Photo name="authConstructionSite" className="auth-context__photo" sizes="(max-width: 1023px) calc(100vw - 48px), 560px" priority />}
            <ul className="auth-capabilities" aria-label={t("Platform areas")}>
              {capabilities.map(([number, title, text, icon]) => <li key={number}>
                <span className="auth-capabilities__top"><span className="auth-capabilities__icon"><Icon name={icon} size={18} /></span><span className="auth-capabilities__number">{number}</span></span>
                <strong>{t(title)}</strong>
                <p>{t(text)}</p>
              </li>)}
            </ul>
            <ol className="auth-workflow" aria-label={t("Procurement workflow")}>
              {workflow.map(([key, label]) => <li key={key}>{label()}</li>)}
            </ol>
            <p className="auth-context__footer">{t("Your account determines which workspaces and actions are available.")}</p>
          </section>
        </div>
      </main>
    </div>
  )
}

// Literal t() calls keep every workflow step covered by the translation completeness test.
const workflow = [
  ['projects', () => t('Projects & Tasks')],
  ['requests', () => t('Material Requests')],
  ['rfqs', () => t('RFQs & Quotations')],
  ['orders', () => t('Purchase Orders')],
  ['deliveries', () => t('Deliveries')],
]

const capabilities = [
  ['01', 'Project coordination', 'Organize construction projects, tasks, teams, and day-to-day execution.', 'projects'],
  ['02', 'Procurement management', 'Manage material catalogs, requests, approvals, RFQs, and quotations.', 'catalog'],
  ['03', 'Supplier & delivery operations', 'Discover suppliers, issue purchase orders, and coordinate deliveries.', 'delivery'],
]

function PasswordIcon({ visible }) {
  return <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" aria-hidden="true" focusable="false"><path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12Z" /><circle cx="12" cy="12" r="3" />{visible && <path d="m3 3 18 18" />}</svg>
}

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
        <span className="auth-brand"><BrandMark /><strong>{t("BuildPro")}</strong></span>
        <span className="eyebrow">{t("Welcome back")}</span>
        <h1 className="auth-title" id="login-title">{t("Sign in to BuildPro")}</h1>
        <p>{t("Use the account provided by your organization.")}</p>
      </header>
      {auth.logoutPending && <div className="auth-notice" role="alert"><strong>{t("Sign-out is not yet confirmed.")}</strong><p>{t("Your private workspace is hidden, but the server session may still be active. Retry sign-out when connected, or sign in explicitly.")}</p><button className="auth-secondary" disabled={auth.pending} onClick={auth.logout}>{t("Retry sign-out")}</button></div>}
      {auth.error && !auth.logoutPending && <div className="auth-error" role="alert" tabIndex={-1} ref={errorRef}><span className="auth-error__icon" aria-hidden="true">!</span><p>{t(auth.error.message)}</p></div>}
      <form onSubmit={submit} noValidate aria-busy={auth.pending} aria-labelledby="login-title">
        <div className="auth-field">
          <label htmlFor="login-email">{t("Email address")}</label>
          <input ref={emailRef} id="login-email" name="email" type="email" inputMode="email" autoComplete="username" autoCapitalize="none" spellCheck={false} maxLength={254} required value={email} disabled={auth.pending} onChange={event => updateField('email', event.target.value)} aria-invalid={Boolean(errors.email)} aria-describedby={errors.email ? 'email-error' : undefined} />
          {errors.email && <p id="email-error" className="auth-field-error">{t(errors.email)}</p>}
        </div>
        <div className="auth-field">
          <label htmlFor="login-password">{t("Password")}</label>
          <div className="auth-password">
            <input ref={passwordRef} id="login-password" name="password" type={visible ? 'text' : 'password'} autoComplete="current-password" required maxLength={1024} value={password} disabled={auth.pending} onChange={event => updateField('password', event.target.value)} aria-invalid={Boolean(errors.password)} aria-describedby={errors.password ? 'password-error' : undefined} />
            <button type="button" disabled={auth.pending} aria-label={visible ? t('Hide password') : t('Show password')} aria-controls="login-password" aria-pressed={visible} onClick={() => setVisible(value => !value)}><PasswordIcon visible={visible} /><span className="sr-only">{visible ? t('Hide') : t('Show')}</span></button>
          </div>
          {errors.password && <p id="password-error" className="auth-field-error">{t(errors.password)}</p>}
        </div>
        <button className="auth-primary" type="submit" disabled={auth.pending || remaining > 0}>{auth.pending ? t('Please wait…') : remaining > 0 ? t('Try again in {seconds}s', { seconds: remaining }) : t('Sign in')}</button>
      </form>
      <p className="auth-help">{t("Need access or help with your account?")}<br />{t("Contact your organization’s administrator.")}</p>
    </div>
  )
}
