import { useEffect, useRef, useState } from 'react'
import { validateCredentials } from './authApi.js'
import { useAuthSession } from './useAuthSession.js'
import './authentication.css'

export function AuthenticationGate({ children }) {
  const auth = useAuthSession()
  if (auth.status === 'authenticated') return children(auth)
  return (
    <main className="auth-page">
      <section className="auth-context" aria-label="BuildPro">
        <div className="brand"><span className="brand__mark" aria-hidden="true">BP</span><strong>BuildPro</strong></div>
        <div><span className="eyebrow eyebrow--dark">Construction procurement</span><h1>A shared workspace.<br />A clear way forward.</h1><p>Connect your team, suppliers and project procurement in one place.</p></div>
        <p className="auth-context__footer">Your account determines which workspaces and actions are available.</p>
      </section>
      <section className="auth-panel" aria-label="Account access">
        {auth.status === 'checking' ? <div role="status"><h2>Checking your session</h2><p>Please wait…</p></div>
          : auth.status === 'unavailable' ? <div className="auth-card"><h2>We couldn’t confirm your session</h2><p role="alert">{auth.error.message}</p><p>Your saved session has been kept. Try again when you’re connected.</p><button className="auth-primary" onClick={auth.retry}>Try again</button><button className="auth-secondary" onClick={auth.logout}>Sign out on this device</button></div>
            : <LoginForm auth={auth} />}
      </section>
    </main>
  )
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
  useEffect(() => { if (!auth.retryAt) return; const timer = setInterval(() => setNow(Date.now()), 1000); return () => clearInterval(timer) }, [auth.retryAt])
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
      <span className="eyebrow">Welcome back</span><h2>Sign in to BuildPro</h2><p>Use the account provided by your organization.</p>
      {auth.logoutPending && <div className="auth-notice" role="alert"><strong>Sign-out is not yet confirmed.</strong><p>Your private workspace is hidden, but the server session may still be active. Retry sign-out when connected, or sign in explicitly.</p><button className="auth-secondary" disabled={auth.pending} onClick={auth.logout}>Retry sign-out</button></div>}
      {auth.error && !auth.logoutPending && <p className="auth-error" role="alert">{auth.error.message}</p>}
      <form onSubmit={submit} noValidate aria-busy={auth.pending}>
        <label htmlFor="login-email">Email address</label>
        <input ref={emailRef} id="login-email" name="email" type="email" autoComplete="username" autoCapitalize="none" spellCheck={false} maxLength={254} required value={email} disabled={auth.pending} onChange={event => setEmail(event.target.value)} aria-invalid={Boolean(errors.email)} aria-describedby={errors.email ? 'email-error' : undefined} />
        {errors.email && <p id="email-error" className="auth-field-error" role="alert">{errors.email}</p>}
        <label htmlFor="login-password">Password</label>
        <div className="auth-password"><input ref={passwordRef} id="login-password" name="password" type={visible ? 'text' : 'password'} autoComplete="current-password" required maxLength={1024} value={password} disabled={auth.pending} onChange={event => setPassword(event.target.value)} aria-invalid={Boolean(errors.password)} aria-describedby={errors.password ? 'password-error' : undefined} /><button type="button" disabled={auth.pending} aria-label={visible ? 'Hide password' : 'Show password'} aria-pressed={visible} onClick={() => setVisible(value => !value)}>{visible ? 'Hide' : 'Show'}</button></div>
        {errors.password && <p id="password-error" className="auth-field-error" role="alert">{errors.password}</p>}
        <button className="auth-primary" type="submit" disabled={auth.pending || remaining > 0}>{auth.pending ? 'Please wait…' : remaining > 0 ? `Try again in ${remaining}s` : 'Sign in'}</button>
      </form>
      <p className="auth-help">Need access or help with your account? Contact your organization’s administrator.</p>
    </div>
  )
}
