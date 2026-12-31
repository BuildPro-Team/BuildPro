# Portfolio and role navigation study

Review the sign-in layout and language switcher together at 320px with enlarged text. Compare the new project toolbar and creation dialog with the current gallery, including focus return, failed saves, permission denial and refresh. Inspect the alternative rail, icon sizing, role styles and Arabic labels in both directions. Retain the existing OFL font files and Apache-licensed symbol data. Keep the current token set as the default until the palette and typography are selected.

The following changes compare the local candidate with main at b7c5384b32407583c8a0aee486ec120c974091d0. Review individual hunks in context. These are inert examples outside the Web build.

## web/src/features/authentication/AuthenticationGate.jsx

````diff
---
+++
@@ -2,22 +2,20 @@
 import { validateCredentials } from './authApi.js'
 import { useAuthSession } from './useAuthSession.js'
-import { BrandMark, Icon } from '../../components/Icon.jsx'
-import { Photo } from '../../components/Photo.jsx'
+import { GoldMark } from '../../components/BrandTile.jsx'
+import { Symbol } from '../../components/Symbol.jsx'
+import { ArchitecturalImage } from '../../components/ArchitecturalImage.jsx'
+import { LanguageSwitcher } from '../../i18n/LanguageSwitcher.jsx'
 import { ThemeSelector } from '../../components/ThemeSelector.jsx'
-import { LanguageSwitcher } from '../../i18n/LanguageSwitcher.jsx'
 import './authentication.css'
 import { t } from '../../i18n/i18n.js'

-function ArchitecturalPattern() {
-  return (
-    <svg className="auth-context__pattern" viewBox="0 0 480 440" fill="none" aria-hidden="true" focusable="false">
-      <g stroke="currentColor" strokeWidth="1">
-        <path d="M32 408h416M72 408V208h112v200M184 408V96h144v312M328 408V160h104v248" />
-        <path d="M72 256h112M72 304h112M72 352h112M112 208v200M144 208v200M184 144h144M184 192h144M184 240h144M184 288h144M184 336h144M184 384h144M232 96v312M280 96v312M328 208h104M328 256h104M328 304h104M328 352h104M376 160v248" />
-        <path d="M48 208h-16v200h16M184 72V56h144v16M448 160h16v248h-16" strokeDasharray="4 6" />
-      </g>
-      <path d="M184 96h144" className="auth-context__pattern-accent" strokeWidth="2" />
-    </svg>
-  )
+function Brand() {
+  return <span className="auth-brand">
+    <GoldMark />
+    <span className="auth-brand__text">
+      <strong>{t("BuildPro")}</strong>
+      <span>{t("Construction procurement")}</span>
+    </span>
+  </span>
 }

@@ -27,47 +25,44 @@
   return (
     <div className="auth-page">
-      <header className="auth-header">
-        <div className="auth-header__inner">
-          <span className="auth-brand"><BrandMark /><strong>{t("BuildPro")}</strong></span>
-          <span className="auth-header__tagline">{t("Construction Procurement Platform")}</span>
-          <div className="appearance-controls">
-            <ThemeSelector />
-            <LanguageSwitcher className="auth-header__language" />
+      {/* Phones and tablets: a compact brand bar keeps the language switch above the form. */}
+      <header className="auth-mobile-bar">
+        <Brand />
+        <div className="auth-preferences"><ThemeSelector /><LanguageSwitcher className="auth-language" /></div>
+      </header>
+      <main className="auth-layout">
+        {/* The sign-in panel leads the DOM so phones reach it without scrolling; the desktop grid places it on the end side. */}
+        <section className="auth-panel" aria-label={t("Account access")}>
+          {auth.status === 'checking' ? <div className="auth-card" role="status"><h1 className="auth-title">{t("Checking your session")}</h1><p>{t("Please wait…")}</p></div>
+            : auth.status === 'unavailable' ? <div className="auth-card"><h1 className="auth-title">{t("We couldn’t confirm your session")}</h1><p role="alert">{t(auth.error.message)}</p><p>{t("Your saved session has been kept. Try again when you’re connected.")}</p><button className="auth-primary" onClick={auth.retry}>{t("Try again")}</button><button className="auth-secondary" onClick={auth.logout}>{t("Sign out on this device")}</button></div>
+              : <LoginForm auth={auth} />}
+        </section>
+        <section className="auth-brand-panel" aria-label={t("BuildPro")}>
+          {/* Signed-in visitors pass through "checking"; defer the image so they never download it. The panel keeps its size. */}
+          {auth.status !== 'checking' && <ArchitecturalImage name="loginTower" className="auth-brand-panel__photo"
+            sizes="(max-width: 1023px) 100vw, 58vw" priority />}
+          <span className="auth-brand-panel__scrim" aria-hidden="true" />
+          <div className="auth-brand-panel__top">
+            <Brand />
+            <div className="auth-preferences"><ThemeSelector /><LanguageSwitcher className="auth-language auth-language--panel" /></div>
           </div>
-        </div>
-      </header>
-      <main className="auth-main">
-        <div className="auth-layout">
-          {/* The sign-in panel leads the DOM so phones reach it without scrolling; desktop grid keeps it on the end side. */}
-          <section className="auth-panel" aria-label={t("Account access")}>
-            {auth.status === 'checking' ? <div className="auth-card" role="status"><h1 className="auth-title">{t("Checking your session")}</h1><p>{t("Please wait…")}</p></div>
-              : auth.status === 'unavailable' ? <div className="auth-card"><h1 className="auth-title">{t("We couldn’t confirm your session")}</h1><p role="alert">{t(auth.error.message)}</p><p>{t("Your saved session has been kept. Try again when you’re connected.")}</p><button className="auth-primary" onClick={auth.retry}>{t("Try again")}</button><button className="auth-secondary" onClick={auth.logout}>{t("Sign out on this device")}</button></div>
-                : <LoginForm auth={auth} />}
-          </section>
-          <section className="auth-context" aria-label={t("BuildPro")}>
-            <ArchitecturalPattern />
-            <div className="auth-context__intro">
-              <span className="eyebrow auth-context__eyebrow"><span aria-hidden="true" />{t("Construction projects & procurement")}</span>
-              <p className="auth-context__headline">{t("One connected workspace for construction project operations and procurement.")}</p>
-              <p className="auth-context__description">{t("BuildPro brings construction managers, site engineers, procurement officers, and suppliers together to coordinate projects, manage materials, streamline purchasing workflows, and track orders through delivery.")}</p>
-              <p className="auth-context__audience"><span>{t("Designed for")}</span>{t("Construction Managers · Site Engineers · Procurement Officers · Suppliers")}</p>
+          <div className="auth-brand-panel__intro">
+            <p className="auth-brand-panel__eyebrow">{t("Project & Material Operations")}</p>
+            <p className="auth-brand-panel__headline">{t("Build smarter. Deliver better.")}</p>
+            <p className="auth-brand-panel__description">{t("One connected workspace for construction procurement. Coordinate material requests, approvals, supplier quotations, purchase orders, and site receiving in one place.")}</p>
+            <div className="auth-lifecycle">
+              <p className="auth-lifecycle__title" id="auth-lifecycle-title">{t("Connected Procurement Lifecycle")}</p>
+              <ol className="auth-lifecycle__steps" aria-labelledby="auth-lifecycle-title">
+                {lifecycle.map(([key, title, text]) => <li key={key}>
+                  <span className="auth-lifecycle__name"><span className="auth-lifecycle__dot" aria-hidden="true" />{title()}</span>
+                  <span className="auth-lifecycle__text">{text()}</span>
+                </li>)}
+              </ol>
             </div>
-            {/* Signed-in visitors pass through "checking"; defer the photo so they never download it. The box keeps its size. */}
-            {auth.status === 'checking'
-              ? <span className="auth-context__photo" aria-hidden="true" />
-              : <Photo name="authConstructionSite" className="auth-context__photo" sizes="(max-width: 1023px) calc(100vw - 48px), 560px" priority />}
-            <ul className="auth-capabilities" aria-label={t("Platform areas")}>
-              {capabilities.map(([number, title, text, icon]) => <li key={number}>
-                <span className="auth-capabilities__top"><span className="auth-capabilities__icon"><Icon name={icon} size={18} /></span><span className="auth-capabilities__number">{number}</span></span>
-                <strong>{t(title)}</strong>
-                <p>{t(text)}</p>
-              </li>)}
-            </ul>
-            <ol className="auth-workflow" aria-label={t("Procurement workflow")}>
-              {workflow.map(([key, label]) => <li key={key}>{label()}</li>)}
-            </ol>
-            <p className="auth-context__footer">{t("Your account determines which workspaces and actions are available.")}</p>
-          </section>
-        </div>
+          </div>
+          <div className="auth-brand-panel__footer">
+            <span>{t("Built for Project Teams & Suppliers")}</span>
+            <span className="auth-brand-panel__mono">{t("LTR · RTL Ready")}</span>
+          </div>
+        </section>
       </main>
     </div>
@@ -75,22 +70,10 @@
 }

-// Literal t() calls keep every workflow step covered by the translation completeness test.
-const workflow = [
-  ['projects', () => t('Projects & Tasks')],
-  ['requests', () => t('Material Requests')],
-  ['rfqs', () => t('RFQs & Quotations')],
-  ['orders', () => t('Purchase Orders')],
-  ['deliveries', () => t('Deliveries')],
+// Literal t() calls keep every lifecycle stage covered by the translation completeness test.
+const lifecycle = [
+  ['requisition', () => t('Requisition'), () => t('Material requests & approvals')],
+  ['sourcing', () => t('Sourcing'), () => t('RFQs & supplier quotations')],
+  ['fulfillment', () => t('Fulfillment'), () => t('Purchase orders & receiving')],
 ]
-
-const capabilities = [
-  ['01', 'Project coordination', 'Organize construction projects, tasks, teams, and day-to-day execution.', 'projects'],
-  ['02', 'Procurement management', 'Manage material catalogs, requests, approvals, RFQs, and quotations.', 'catalog'],
-  ['03', 'Supplier & delivery operations', 'Discover suppliers, issue purchase orders, and coordinate deliveries.', 'delivery'],
-]
-
-function PasswordIcon({ visible }) {
-  return <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" aria-hidden="true" focusable="false"><path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12Z" /><circle cx="12" cy="12" r="3" />{visible && <path d="m3 3 18 18" />}</svg>
-}

 function LoginForm({ auth }) {
@@ -122,28 +105,33 @@
     <div className="auth-card">
       <header className="auth-card__header">
-        <span className="auth-brand"><BrandMark /><strong>{t("BuildPro")}</strong></span>
-        <span className="eyebrow">{t("Welcome back")}</span>
-        <h1 className="auth-title" id="login-title">{t("Sign in to BuildPro")}</h1>
-        <p>{t("Use the account provided by your organization.")}</p>
+        <h1 className="auth-title" id="login-title">{t("Sign in to your workspace")}</h1>
+        <p>{t("Use your BuildPro account credentials to access your assigned projects and procurement queues.")}</p>
       </header>
       {auth.logoutPending && <div className="auth-notice" role="alert"><strong>{t("Sign-out is not yet confirmed.")}</strong><p>{t("Your private workspace is hidden, but the server session may still be active. Retry sign-out when connected, or sign in explicitly.")}</p><button className="auth-secondary" disabled={auth.pending} onClick={auth.logout}>{t("Retry sign-out")}</button></div>}
-      {auth.error && !auth.logoutPending && <div className="auth-error" role="alert" tabIndex={-1} ref={errorRef}><span className="auth-error__icon" aria-hidden="true">!</span><p>{t(auth.error.message)}</p></div>}
+      {auth.error && !auth.logoutPending && <div className="auth-error" role="alert" tabIndex={-1} ref={errorRef}><Symbol name="error" size={18} className="auth-error__icon" /><p>{t(auth.error.message)}</p></div>}
       <form onSubmit={submit} noValidate aria-busy={auth.pending} aria-labelledby="login-title">
         <div className="auth-field">
           <label htmlFor="login-email">{t("Email address")}</label>
-          <input ref={emailRef} id="login-email" name="email" type="email" inputMode="email" autoComplete="username" autoCapitalize="none" spellCheck={false} maxLength={254} required value={email} disabled={auth.pending} onChange={event => updateField('email', event.target.value)} aria-invalid={Boolean(errors.email)} aria-describedby={errors.email ? 'email-error' : undefined} />
+          <div className="auth-input">
+            <Symbol name="mail" size={20} className="auth-input__icon" />
+            <input ref={emailRef} id="login-email" name="email" type="email" inputMode="email" autoComplete="username" autoCapitalize="none" spellCheck={false} maxLength={254} required value={email} placeholder={t("name@company.com")} disabled={auth.pending} onChange={event => updateField('email', event.target.value)} aria-invalid={Boolean(errors.email)} aria-describedby={errors.email ? 'email-error' : undefined} />
+          </div>
           {errors.email && <p id="email-error" className="auth-field-error">{t(errors.email)}</p>}
         </div>
         <div className="auth-field">
           <label htmlFor="login-password">{t("Password")}</label>
-          <div className="auth-password">
-            <input ref={passwordRef} id="login-password" name="password" type={visible ? 'text' : 'password'} autoComplete="current-password" required maxLength={1024} value={password} disabled={auth.pending} onChange={event => updateField('password', event.target.value)} aria-invalid={Boolean(errors.password)} aria-describedby={errors.password ? 'password-error' : undefined} />
-            <button type="button" disabled={auth.pending} aria-label={visible ? t('Hide password') : t('Show password')} aria-controls="login-password" aria-pressed={visible} onClick={() => setVisible(value => !value)}><PasswordIcon visible={visible} /><span className="sr-only">{visible ? t('Hide') : t('Show')}</span></button>
+          <div className="auth-input auth-password">
+            <Symbol name="lock" size={20} className="auth-input__icon" />
+            <input ref={passwordRef} id="login-password" name="password" type={visible ? 'text' : 'password'} autoComplete="current-password" required maxLength={1024} value={password} placeholder={t("Enter your password")} disabled={auth.pending} onChange={event => updateField('password', event.target.value)} aria-invalid={Boolean(errors.password)} aria-describedby={errors.password ? 'password-error' : undefined} />
+            <button type="button" disabled={auth.pending} aria-label={visible ? t('Hide password') : t('Show password')} aria-controls="login-password" aria-pressed={visible} onClick={() => setVisible(value => !value)}><Symbol name={visible ? 'visibilityOff' : 'visibility'} size={18} /><span className="sr-only">{visible ? t('Hide') : t('Show')}</span></button>
           </div>
           {errors.password && <p id="password-error" className="auth-field-error">{t(errors.password)}</p>}
         </div>
-        <button className="auth-primary" type="submit" disabled={auth.pending || remaining > 0}>{auth.pending ? t('Please wait…') : remaining > 0 ? t('Try again in {seconds}s', { seconds: remaining }) : t('Sign in')}</button>
+        <button className="auth-primary auth-submit" type="submit" disabled={auth.pending || remaining > 0}>
+          <span>{auth.pending ? t('Please wait…') : remaining > 0 ? t('Try again in {seconds}s', { seconds: remaining }) : t('Sign in')}</span>
+          <Symbol name="arrowForward" size={18} />
+        </button>
       </form>
-      <p className="auth-help">{t("Need access or help with your account?")}<br />{t("Contact your organization’s administrator.")}</p>
+      <p className="auth-help">{t("Need workspace access or role permissions? Contact your organization administrator.")}</p>
     </div>
   )
````

## web/src/features/authentication/authentication.css

````diff
---
+++
@@ -1,3 +1,3 @@
-/* Shared buttons (Stitch button-primary / button-secondary) ------------- */
+/* Shared buttons (Architectural UI button-primary / button-secondary) ---- */
 .auth-primary,
 .auth-secondary {
@@ -11,6 +11,7 @@
   border-radius: var(--bp-radius-md);
   font-size: 13px;
-  font-weight: 500;
+  font-weight: 600;
   line-height: 18px;
+  letter-spacing: 0.1px;
   text-align: center;
   text-decoration: none;
@@ -18,87 +19,111 @@
   transition: background-color var(--bp-duration-state) ease-out, border-color var(--bp-duration-state) ease-out;
 }
-.auth-primary { border-color: var(--bp-accent); color: var(--bp-on-accent); background: var(--bp-accent); }
-.auth-primary:hover:not(:disabled) { border-color: var(--bp-accent-hover); background: var(--bp-accent-hover); }
-.auth-secondary { border-color: var(--bp-outline-variant); color: var(--bp-text); background: var(--bp-surface); }
+.auth-primary { border-color: var(--bp-control); color: var(--bp-on-control); background: var(--bp-control); }
+.auth-primary:hover:not(:disabled) { border-color: var(--bp-control-hover); background: var(--bp-control-hover); }
+.auth-secondary { border-color: var(--bp-outline-hover); color: var(--bp-text); background: var(--bp-surface); }
 .auth-secondary:hover:not(:disabled) { border-color: var(--bp-outline-hover); background: var(--bp-surface-subtle); }
 .auth-primary:disabled, .auth-secondary:disabled, .auth-password button:disabled { opacity: .55; cursor: not-allowed; }
 .auth-primary:focus-visible, .auth-secondary:focus-visible, .auth-password button:focus-visible, .auth-error:focus { outline: 2px solid var(--bp-focus); outline-offset: 2px; }
+.auth-primary:focus-visible { outline-color: var(--bp-accent); }
 @media (pointer: coarse), (max-width: 820px) { .auth-primary, .auth-secondary { min-height: 44px; } }

-/* Login (Stitch 01 — Login & Product Introduction) ---------------------- */
-.auth-page { display: flex; min-height: 100dvh; flex-direction: column; background: var(--bp-canvas); }
-.auth-header { border-bottom: 1px solid var(--bp-outline-variant); background: var(--bp-surface); }
-.auth-header__inner { display: flex; width: min(1280px, 100%); height: 64px; align-items: center; justify-content: space-between; gap: var(--bp-space-md); margin: 0 auto; padding: 0 var(--bp-space-xl); }
-.auth-brand { display: inline-flex; align-items: center; gap: var(--bp-space-sm); }
-.auth-brand strong { color: var(--bp-text); font-size: 16px; font-weight: 600; line-height: 24px; letter-spacing: -0.01em; }
-.auth-header__tagline { color: var(--bp-muted); font-size: 12px; font-weight: 500; line-height: 16px; text-align: end; }
-.auth-main { display: flex; flex: 1; align-items: center; }
-.auth-layout { display: grid; width: min(1280px, 100%); grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); align-items: center; gap: 48px; margin: 0 auto; padding: var(--bp-space-xl); }
-.auth-context { position: relative; display: grid; gap: var(--bp-space-lg); min-width: 0; }
-.auth-context > :not(.auth-context__pattern) { position: relative; z-index: 1; }
-.auth-context__pattern { position: absolute; z-index: 0; top: -24px; inset-inline-end: -24px; width: 280px; color: var(--bp-outline-variant); opacity: .7; pointer-events: none; }
-.auth-context__pattern-accent { stroke: var(--bp-accent); }
-.auth-context__intro { display: grid; gap: var(--bp-space-sm); max-width: 672px; }
-.auth-context__eyebrow { display: inline-flex; align-items: center; gap: var(--bp-space-xs); }
-.auth-context__eyebrow > span { width: 8px; height: 8px; border-radius: 50%; background: var(--bp-accent); }
-.auth-context__headline { margin: 0; color: var(--bp-text); font-size: 28px; font-weight: 700; line-height: 34px; letter-spacing: -0.025em; text-wrap: balance; }
-.auth-context__description { margin: 0; color: var(--bp-on-surface-variant); font-size: 14px; line-height: 1.625; text-wrap: pretty; }
-.auth-context__audience { display: flex; flex-wrap: wrap; align-items: center; gap: var(--bp-space-2xs) var(--bp-space-sm); margin: 0; padding-top: var(--bp-space-xs); color: var(--bp-text); font-size: 12px; font-weight: 500; line-height: 16px; }
-.auth-context__audience > span { padding: var(--bp-space-2xs) var(--bp-space-xs); border-radius: var(--bp-radius-md); color: var(--bp-on-accent-container); background: var(--bp-accent-container); font-size: 11px; font-weight: 600; line-height: 14px; letter-spacing: .05em; text-transform: uppercase; }
-.auth-capabilities { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); margin: 0; padding: 0; border-block: 1px solid var(--bp-outline-variant); list-style: none; }
-.auth-capabilities li { display: grid; align-content: start; gap: var(--bp-space-xs); padding: var(--bp-space-md); }
-.auth-capabilities li:first-child { padding-inline-start: 0; }
-.auth-capabilities li:last-child { padding-inline-end: 0; }
-.auth-capabilities li + li { border-inline-start: 1px solid var(--bp-outline-variant); }
-.auth-capabilities__top { display: flex; align-items: center; justify-content: space-between; }
-.auth-capabilities__icon { display: inline-grid; width: 32px; height: 32px; place-items: center; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); color: var(--bp-primary); background: var(--bp-surface); }
-.auth-capabilities li:nth-child(2) .auth-capabilities__icon { border-color: color-mix(in srgb, var(--bp-accent) 40%, transparent); color: var(--bp-on-accent-container); background: var(--bp-accent-container); }
-.auth-capabilities__number { padding: 0 var(--bp-space-2xs); border-radius: var(--bp-radius-md); color: var(--bp-on-accent-container); background: var(--bp-accent-container); font-family: var(--bp-font-mono); font-size: 12px; font-weight: 500; line-height: 16px; }
-.auth-capabilities strong { padding-top: var(--bp-space-2xs); color: var(--bp-text); font-size: 11px; font-weight: 600; line-height: 14px; letter-spacing: .05em; text-transform: uppercase; }
-.auth-capabilities p { margin: 0; color: var(--bp-on-surface-variant); font-size: 13px; line-height: 18px; }
-.auth-workflow { display: flex; align-items: stretch; gap: var(--bp-space-xs); margin: 0; padding: var(--bp-space-md); border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-surface); list-style: none; counter-reset: step; }
-.auth-workflow li { position: relative; display: flex; flex: 1; min-width: 0; flex-direction: column; justify-content: space-between; gap: var(--bp-space-xs); padding: var(--bp-space-xs); border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); color: var(--bp-text); background: var(--bp-canvas); font-size: 11px; font-weight: 600; line-height: 1.25; letter-spacing: .03em; }
-.auth-workflow li::before { content: ''; display: block; height: 6px; border-radius: 999px; background: linear-gradient(90deg, var(--bp-primary) 0 6px, transparent 6px 10px, color-mix(in srgb, var(--bp-primary) 15%, transparent) 10px); }
-.auth-workflow li:nth-child(2) { border-color: color-mix(in srgb, var(--bp-accent) 50%, transparent); background: color-mix(in srgb, var(--bp-accent-container) 40%, transparent); }
-.auth-workflow li:nth-child(2)::before { background: linear-gradient(90deg, var(--bp-accent) 0 6px, transparent 6px 10px, color-mix(in srgb, var(--bp-accent) 40%, transparent) 10px); }
-.auth-workflow li:last-child::before { background: linear-gradient(90deg, var(--bp-success) 0 6px, transparent 6px 10px, color-mix(in srgb, var(--bp-success) 30%, transparent) 10px); }
-.auth-workflow li:dir(rtl)::before { transform: scaleX(-1); }
-/* Login photograph: fixed aspect ratio reserves space before decode (no layout shift); real photos are not mirrored. */
-.auth-context__photo { display: block; overflow: hidden; inline-size: 100%; max-inline-size: 560px; aspect-ratio: 8 / 3; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-primary-container); box-shadow: var(--bp-shadow-card); }
-.auth-context__photo img { display: block; inline-size: 100%; block-size: 100%; object-fit: cover; }
-.auth-context__footer { margin: 0; color: var(--bp-muted); font-size: 12px; line-height: 16px; }
-.auth-panel { display: flex; min-width: 0; justify-content: flex-end; }
-@media (min-width: 1024px) { .auth-context { grid-column: 1; grid-row: 1; } .auth-panel { grid-column: 2; grid-row: 1; } }
-.auth-card { display: grid; width: 100%; max-width: 440px; min-width: 0; gap: var(--bp-space-lg); padding: var(--bp-space-xl); border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-surface); box-shadow: 0 8px 24px rgba(20, 34, 56, .06), 0 1px 2px rgba(20, 34, 56, .04); }
+/* Login (Architectural UI 01 · Premium Login) ---------------------------- */
+.auth-page { --auth-mint: #cce8e2; min-height: 100dvh; color: var(--bp-text); background: var(--bp-canvas); }
+.auth-layout { display: grid; min-height: 100dvh; grid-template-columns: repeat(12, minmax(0, 1fr)); }
+.auth-panel { display: flex; min-width: 0; grid-column: 8 / span 5; grid-row: 1; flex-direction: column; justify-content: center; padding: 48px 64px; background: var(--bp-canvas); }
+
+.auth-brand { display: inline-flex; min-width: 0; align-items: center; gap: var(--bp-space-sm); }
+.auth-brand__text { display: grid; min-width: 0; }
+.auth-brand__text strong { color: var(--bp-on-primary); font-family: var(--bp-font-display); font-size: 18px; font-weight: 600; line-height: 24px; letter-spacing: -0.1px; }
+.auth-brand__text span { color: var(--auth-mint); font-family: var(--bp-font-mono); font-size: 12px; font-weight: 500; line-height: 16px; text-transform: uppercase; white-space: nowrap; }
+
+/* Brand panel: local construction image at 35% under a 70% forest-green scrim. */
+.auth-brand-panel { position: relative; isolation: isolate; display: flex; min-width: 0; grid-column: 1 / span 7; grid-row: 1; flex-direction: column; justify-content: space-between; overflow: hidden; padding: 48px; color: var(--bp-on-primary); background: var(--bp-primary); }
+.auth-brand-panel__photo { position: absolute; inset: 0; z-index: -2; display: block; inline-size: 100%; block-size: 100%; object-fit: cover; opacity: 0.35; }
+.auth-brand-panel__scrim { position: absolute; inset: 0; z-index: -1; background: rgb(19 44 40 / 0.7); }
+.auth-brand-panel__top { display: flex; align-items: center; justify-content: space-between; gap: var(--bp-space-md); }
+.auth-brand-panel__intro { max-inline-size: 576px; margin-block: auto; padding-block: 48px; }
+.auth-brand-panel__eyebrow { margin: 0 0 var(--bp-space-md); color: var(--bp-accent); font-family: var(--bp-font-mono); font-size: 12px; font-weight: 500; line-height: 16px; letter-spacing: 0.1em; text-transform: uppercase; }
+.auth-brand-panel__headline { margin: 0 0 20px; color: var(--bp-on-primary); font-family: var(--bp-font-display); font-size: 44px; font-weight: 600; line-height: 50px; letter-spacing: -0.75px; text-wrap: balance; }
+.auth-brand-panel__description { margin: 0 0 40px; color: var(--auth-mint); font-size: 15px; line-height: 24px; text-wrap: pretty; }
+.auth-lifecycle { padding-block-start: var(--bp-space-lg); border-block-start: 1px solid rgb(255 255 255 / 0.2); }
+.auth-lifecycle__title { margin: 0 0 var(--bp-space-md); color: var(--auth-mint); font-size: 12px; font-weight: 600; line-height: 16px; letter-spacing: 0.25px; }
+.auth-lifecycle__steps { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: var(--bp-space-md); margin: 0; padding: 0; list-style: none; }
+.auth-lifecycle__steps li { display: flex; flex-direction: column; gap: var(--bp-space-2xs); }
+.auth-lifecycle__name { display: flex; align-items: center; gap: var(--bp-space-xs); color: var(--bp-on-primary); font-size: 12px; font-weight: 600; line-height: 16px; letter-spacing: 0.25px; }
+.auth-lifecycle__dot { inline-size: 8px; block-size: 8px; flex: none; border-radius: var(--bp-radius-full); background: var(--bp-accent); }
+.auth-lifecycle__text { color: var(--auth-mint); font-size: 13px; font-weight: 500; line-height: 18px; }
+.auth-brand-panel__footer { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--bp-space-xs) var(--bp-space-md); padding-block-start: var(--bp-space-lg); border-block-start: 1px solid rgb(255 255 255 / 0.2); color: var(--auth-mint); font-size: 13px; font-weight: 500; line-height: 18px; }
+.auth-brand-panel__mono { font-family: var(--bp-font-mono); font-size: 12px; line-height: 16px; }
+
+/* Language switch on the dark brand surfaces. */
+.language-switcher.auth-language { border-color: rgb(255 255 255 / 0.25); color: var(--bp-on-primary); background: transparent; }
+.language-switcher.auth-language .language-switcher__icon, .language-switcher.auth-language .language-switcher__divider { color: var(--auth-mint); }
+.language-switcher.auth-language .language-switcher__option { color: var(--auth-mint); }
+.language-switcher.auth-language .language-switcher__option:hover { color: var(--bp-on-primary); background: var(--bp-secondary); }
+.language-switcher.auth-language .language-switcher__option[aria-pressed="true"] { color: var(--bp-on-accent); background: var(--bp-accent); }
+.auth-language :focus-visible { outline-color: var(--bp-accent); }
+.auth-preferences { display: flex; flex-wrap: wrap; align-items: center; justify-content: flex-end; gap: var(--bp-space-xs); }
+.auth-preferences .theme-selector { color-scheme: dark; border-color: rgb(255 255 255 / 0.25); color: var(--bp-on-primary); background: var(--bp-primary); }
+.auth-preferences .theme-selector:focus-visible { outline-color: var(--bp-accent); }
+.auth-mobile-bar { display: none; }
+
+/* Form panel */
+.auth-card { display: flex; width: 100%; max-width: 448px; min-width: 0; min-block-size: 470px; flex-direction: column; justify-content: center; gap: var(--bp-space-xl); margin-inline: auto; }
 .auth-card > * { margin: 0; }
-.auth-card__header { display: grid; gap: var(--bp-space-2xs); }
-.auth-card__header .auth-brand { margin-bottom: var(--bp-space-sm); }
-.auth-title { margin: 0; color: var(--bp-text); font-size: 24px; font-weight: 600; line-height: 32px; letter-spacing: -0.02em; }
-.auth-card p { color: var(--bp-on-surface-variant); }
-.auth-card__header > p { margin: 0; font-size: 14px; line-height: 20px; }
-.auth-card form { display: grid; gap: var(--bp-space-md); }
-.auth-field { display: grid; gap: var(--bp-space-xs); min-width: 0; }
-.auth-field label { color: var(--bp-text); font-size: 13px; font-weight: 500; line-height: 18px; }
-.auth-field input { width: 100%; min-width: 0; min-height: 52px; padding: 0 var(--bp-space-sm); border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); color: var(--bp-text); background: var(--bp-surface); font-size: 14px; line-height: 20px; transition: border-color var(--bp-duration-state) ease-out, box-shadow var(--bp-duration-state) ease-out; }
-.auth-field input:focus { border-color: var(--bp-primary); box-shadow: 0 0 0 2px var(--bp-focus-ring); }
-.auth-field input:focus-visible { outline: 2px solid var(--bp-focus); outline-offset: 1px; }
+.auth-card__header { display: grid; gap: var(--bp-space-xs); }
+.auth-title { margin: 0; color: var(--bp-text); font-family: var(--bp-font-display); font-size: 28px; font-weight: 600; line-height: 34px; letter-spacing: -0.4px; }
+.auth-card p { color: var(--bp-on-surface-subtle); }
+.auth-card__header > p { margin: 0; font-size: 14px; line-height: 21px; }
+.auth-card form { display: grid; gap: 20px; }
+.auth-field { display: grid; gap: 6px; min-width: 0; }
+.auth-field label { color: var(--bp-text); font-size: 12px; font-weight: 600; line-height: 16px; letter-spacing: 0.25px; }
+.auth-input { position: relative; display: flex; min-width: 0; align-items: center; }
+.auth-input__icon { position: absolute; inset-inline-start: 12px; color: var(--bp-on-surface-subtle); pointer-events: none; }
+.auth-field input { width: 100%; min-width: 0; min-height: 44px; padding: 10px 14px; padding-inline-start: 40px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); color: var(--bp-text); background: var(--bp-surface); font-size: 14px; line-height: 21px; transition: border-color var(--bp-duration-state) ease-out, box-shadow var(--bp-duration-state) ease-out; }
+.auth-field input::placeholder { color: var(--bp-on-surface-subtle); opacity: 0.75; }
+.auth-field input:focus { border-color: var(--bp-focus); box-shadow: 0 0 0 2px rgb(19 44 40 / 0.2); outline: none; }
+.auth-field input:focus-visible { outline: 2px solid transparent; }
 .auth-field input[aria-invalid="true"] { border-color: var(--bp-danger); }
-.auth-field input[aria-invalid="true"]:focus { box-shadow: 0 0 0 2px rgb(220 38 38 / .15); }
-.auth-password { position: relative; min-width: 0; }
-.auth-password input { padding-inline-end: 52px; }
-.auth-password button { position: absolute; inset-block: 4px; inset-inline-end: 4px; display: inline-flex; min-width: 44px; min-height: 44px; align-items: center; justify-content: center; padding: 0; border: 0; border-radius: var(--bp-radius-sm); color: var(--bp-muted); background: transparent; cursor: pointer; }
-.auth-password button svg { width: 18px; height: 18px; flex: none; }
+.auth-field input[aria-invalid="true"]:focus { box-shadow: 0 0 0 2px rgb(186 26 26 / 0.15); }
+.auth-password input { padding-inline-end: 48px; }
+.auth-password button { position: absolute; inset-inline-end: 4px; display: inline-flex; min-width: 40px; min-height: 40px; align-items: center; justify-content: center; padding: 0; border: 0; border-radius: var(--bp-radius-sm); color: var(--bp-on-surface-subtle); background: transparent; cursor: pointer; }
 .auth-password button:hover:not(:disabled) { color: var(--bp-text); background: var(--bp-surface-subtle); }
-.auth-card form > .auth-primary { width: 100%; min-height: 44px; margin-top: var(--bp-space-xs); font-size: 13px; }
+.auth-card form > .auth-submit { width: 100%; min-height: 48px; margin-top: 0; padding: 12px 20px; font-size: 14px; line-height: 20px; }
 .auth-card > .auth-primary, .auth-card > .auth-secondary { width: 100%; }
-.auth-card .auth-help { padding-top: var(--bp-space-md); border-top: 1px solid var(--bp-outline-variant); color: var(--bp-muted); font-size: 13px; line-height: 18px; text-align: center; }
-.auth-error { display: flex; align-items: flex-start; gap: var(--bp-space-sm); padding: var(--bp-space-sm); border: 1px solid rgb(220 38 38 / .3); border-radius: var(--bp-radius-md); background: var(--bp-error-container); }
+.auth-card .auth-help { padding-top: var(--bp-space-lg); border-top: 1px solid var(--bp-outline-variant); color: var(--bp-on-surface-subtle); font-size: 13px; font-weight: 500; line-height: 18px; }
+.auth-error { display: flex; align-items: flex-start; gap: var(--bp-space-sm); padding: var(--bp-space-sm); border: 1px solid rgb(186 26 26 / .3); border-radius: var(--bp-radius-md); background: var(--bp-error-container); }
 .auth-card .auth-error p { margin: 0; color: var(--bp-on-error-container); font-size: 13px; line-height: 18px; }
-.auth-error__icon { display: grid; flex: none; place-items: center; width: 18px; height: 18px; margin-top: 1px; border: 1.5px solid currentColor; border-radius: 50%; color: var(--bp-danger); font-size: 11px; font-weight: 700; }
-.auth-card .auth-field-error { margin: 0; color: var(--bp-danger); font-size: 13px; line-height: 18px; }
+.auth-error__icon { margin-top: 0; color: var(--bp-danger); }
+.auth-card .auth-field-error { margin: 0; color: var(--bp-danger); font-size: 13px; font-weight: 500; line-height: 18px; }
 .auth-notice { display: grid; gap: var(--bp-space-xs); padding: var(--bp-space-sm); border: 1px solid color-mix(in srgb, var(--bp-warning) 40%, transparent); border-radius: var(--bp-radius-md); color: var(--bp-on-warning-container); background: var(--bp-warning-container); font-size: 13px; line-height: 18px; }
 .auth-notice p { margin: 0; }
 .auth-notice .auth-secondary { justify-self: start; }

+@media (max-width: 1279px) {
+  .auth-panel { padding: 48px 40px; }
+  .auth-brand-panel { padding: 40px; }
+  .auth-brand-panel__headline { font-size: 38px; line-height: 44px; }
+}
+@media (max-width: 1023px) {
+  .auth-layout { min-height: auto; grid-template-columns: minmax(0, 1fr); }
+  .auth-mobile-bar { display: flex; align-items: center; justify-content: space-between; gap: var(--bp-space-sm); padding: var(--bp-space-sm) var(--bp-space-lg); color: var(--bp-on-primary); background: var(--bp-primary); }
+  .auth-panel { grid-column: 1; grid-row: 1; padding: var(--bp-space-xl) var(--bp-space-lg) var(--bp-space-section); }
+  .auth-brand-panel { grid-column: 1; grid-row: 2; padding: var(--bp-space-xl) var(--bp-space-lg); }
+  .auth-brand-panel__top { display: none; }
+  .auth-brand-panel__intro { margin-block: 0; padding-block: 0 var(--bp-space-xl); }
+  .auth-brand-panel__headline { font-size: 30px; line-height: 36px; letter-spacing: -0.5px; }
+}
+@media (max-width: 599px) {
+  .auth-mobile-bar { padding-inline: var(--bp-space-md); }
+  .auth-panel { padding: var(--bp-space-lg) var(--bp-space-md) var(--bp-space-xl); }
+  .auth-brand-panel { padding: var(--bp-space-xl) var(--bp-space-md); }
+  .auth-lifecycle__steps { grid-template-columns: minmax(0, 1fr); }
+  .auth-brand-panel__description { margin-block-end: var(--bp-space-xl); }
+}
+@media (max-width: 479px) {
+  .auth-mobile-bar .auth-brand__text span { display: none; }
+  .auth-mobile-bar .bp-gold-mark { inline-size: 36px; block-size: 36px; }
+}
 /* Account & Workspace Access (Stitch 36) -------------------------------- */
 .account-page { display: grid; max-width: 880px; gap: var(--bp-space-xs); }
@@ -112,28 +137,4 @@
 .account-roles li { display: inline-flex; align-items: center; gap: var(--bp-space-2xs); padding: var(--bp-space-2xs) var(--bp-space-sm); border-radius: var(--bp-radius-full); color: var(--bp-on-primary-container); background: var(--bp-primary-container); font-size: 12px; font-weight: 500; line-height: 16px; }

-@media (max-width: 1023px) {
-  .auth-layout { grid-template-columns: minmax(0, 1fr); gap: var(--bp-space-xl); padding: var(--bp-space-lg); }
-  .auth-panel { justify-content: center; }
-  .auth-context__pattern { display: none; }
-}
-@media (max-width: 767px) {
-  .auth-header__inner {
-    height: auto;
-    min-height: 64px;
-    flex-wrap: wrap;
-    row-gap: var(--bp-space-xs);
-    padding: var(--bp-space-xs) var(--bp-space-md);
-  }
-  .auth-layout { padding: var(--bp-space-lg) var(--bp-space-md); }
-  .auth-workflow { display: none; }
-  .auth-capabilities { grid-template-columns: minmax(0, 1fr); }
-  .auth-capabilities li, .auth-capabilities li:first-child, .auth-capabilities li:last-child { padding: var(--bp-space-md) 0; }
-  .auth-capabilities li + li { border-top: 1px solid var(--bp-outline-variant); border-inline-start: 0; }
-  .auth-card { padding: var(--bp-space-lg); }
-}
-@media (max-width: 479px) {
-  .auth-header__tagline { display: none; }
-  .auth-context__headline { font-size: 24px; line-height: 30px; }
-}

 /* Account landing: role cover + roles beside account access ------------- */
@@ -155,4 +156,11 @@

 /* The session check reserves the sign-in card's size, so swapping to the form does not shift the page (CLS). */
-.auth-card[role="status"] { min-block-size: 525px; align-content: center; justify-items: center; text-align: center; }
-@media (max-width: 767px) { .auth-card[role="status"] { min-block-size: 509px; } }
+.auth-card[role="status"] { align-items: center; text-align: center; }
+
+/* Touch and narrow layouts: 44px targets, so the inset password toggle needs a taller field. */
+@media (pointer: coarse), (max-width: 820px) { .auth-field input { min-height: 52px; } .auth-password button { min-width: 44px; min-height: 44px; } }
+
+/* Email and password stay left-to-right in Arabic (machine-readable values), while their icon sits on the
+   reading-start (right) side: reserve physical padding so typed text never runs under the icon or toggle. */
+:root[dir="rtl"] .auth-input input { padding-right: 40px; padding-left: 14px; }
+:root[dir="rtl"] .auth-password input { padding-left: 48px; }
````

## web/src/features/project-management/ProjectControls.jsx

````diff
---
+++
@@ -2,4 +2,5 @@
 import { displayDate, projectNameError, roleLabel, searchError, trimProjectText } from './projectValidation.js'
 import { t } from '../../i18n/i18n.js'
+import { Symbol } from '../../components/Symbol.jsx'

 export function ProjectNotice({ error, children }) {
@@ -22,5 +23,7 @@
   </nav>
 }
-export function ProjectFilters({ label, query, onChange, projectList = false }) {
+// `toolbar` is the Projects Portfolio presentation: the same controls with visually hidden labels, a search icon
+// submit and no page-size field (the portfolio renders PageSizeSelect in its pagination footer instead).
+export function ProjectFilters({ label, query, onChange, projectList = false, toolbar = false }) {
   const id = useId(); const [search, setSearch] = useState(query.search ?? ''); const [error, setError] = useState(null)
   function apply(event) {
@@ -28,15 +31,21 @@
     if (!next) onChange({ ...query, search: trimProjectText(search), page: 1 })
   }
-  return <form className="project-filters" onSubmit={apply} noValidate aria-label={`${label} filters`}>
-    <div className="project-field project-search"><label htmlFor={id}>{t('Search {label}', { label: t(label).toLowerCase() })}</label>
-      <div className="project-search-input"><input id={id} type="search" value={search} onChange={event => { setSearch(event.target.value); setError(null) }} aria-invalid={Boolean(error)} aria-describedby={error ? `${id}-error` : undefined} /><button className="auth-secondary" type="submit">{t("Search")}</button></div>
+  const labelClass = toolbar ? 'sr-only' : undefined
+  return <form className={`project-filters${toolbar ? ' project-filters--toolbar' : ''}`} onSubmit={apply} noValidate aria-label={`${label} filters`}>
+    <div className="project-field project-search"><label htmlFor={id} className={labelClass}>{t('Search {label}', { label: t(label).toLowerCase() })}</label>
+      <div className="project-search-input"><input id={id} type="search" value={search} placeholder={toolbar ? t('Search project name...') : undefined} onChange={event => { setSearch(event.target.value); setError(null) }} aria-invalid={Boolean(error)} aria-describedby={error ? `${id}-error` : undefined} />
+        <button className={toolbar ? 'project-search-submit' : 'auth-secondary'} type="submit">{toolbar ? <><Symbol name="search" size={18} /><span className="sr-only">{t("Search")}</span></> : t("Search")}</button></div>
       {error && <p className="project-field-error" id={`${id}-error`} role="alert">{t(error)}</p>}
     </div>
-    {projectList && <div className="project-field"><label htmlFor={`${id}-status`}>{t("Status")}</label><select id={`${id}-status`} value={query.status ?? ''} onChange={event => onChange({ ...query, status: event.target.value, page: 1 })}><option value="">{t("All statuses")}</option><option value="ACTIVE">{t("Active")}</option><option value="COMPLETED">{t("Completed")}</option></select></div>}
-    <div className="project-field"><label htmlFor={`${id}-sort`}>{t("Name order")}</label><select id={`${id}-sort`} value={query.direction ?? 'asc'} onChange={event => onChange({ ...query, direction: event.target.value, page: 1 })}><option value="asc">{t("A to Z")}</option><option value="desc">{t("Z to A")}</option></select></div>
-    <div className="project-field"><label htmlFor={`${id}-size`}>{t("Per page")}</label><select id={`${id}-size`} value={query.pageSize ?? 25} onChange={event => onChange({ ...query, pageSize: Number(event.target.value), page: 1 })}>{[10, 25, 50].map(size => <option value={size} key={size}>{size}</option>)}</select></div>
+    {projectList && <div className="project-field"><label htmlFor={`${id}-status`} className={labelClass}>{t("Status")}</label><select id={`${id}-status`} value={query.status ?? ''} onChange={event => onChange({ ...query, status: event.target.value, page: 1 })}><option value="">{t("All statuses")}</option><option value="ACTIVE">{t("Active")}</option><option value="COMPLETED">{t("Completed")}</option></select></div>}
+    <div className="project-field"><label htmlFor={`${id}-sort`} className={labelClass}>{t("Name order")}</label><select id={`${id}-sort`} value={query.direction ?? 'asc'} onChange={event => onChange({ ...query, direction: event.target.value, page: 1 })}><option value="asc">{t("A to Z")}</option><option value="desc">{t("Z to A")}</option></select></div>
+    {!toolbar && <div className="project-field"><label htmlFor={`${id}-size`}>{t("Per page")}</label><select id={`${id}-size`} value={query.pageSize ?? 25} onChange={event => onChange({ ...query, pageSize: Number(event.target.value), page: 1 })}>{[10, 25, 50].map(size => <option value={size} key={size}>{size}</option>)}</select></div>}
   </form>
 }
-export function ProjectNameForm({ label = 'Project name', value, onChange, onSubmit, onCancel, pending, error, submitLabel, disabled = false }) {
+export function PageSizeSelect({ query, onChange }) {
+  const id = useId()
+  return <div className="project-field project-page-size"><label htmlFor={id}>{t("Per page")}</label><select id={id} value={query.pageSize ?? 25} onChange={event => onChange({ ...query, pageSize: Number(event.target.value), page: 1 })}>{[10, 25, 50].map(size => <option value={size} key={size}>{size}</option>)}</select></div>
+}
+export function ProjectNameForm({ label = 'Project name', value, onChange, onSubmit, onCancel, pending, error, submitLabel, disabled = false, cancelFirst = false }) {
   const id = useId(); const input = useRef(null); const [localError, setLocalError] = useState(null)
   const validation = localError || (error?.fields?.includes('name') || error?.status === 422 ? 'Enter a valid Project name of 1–200 characters.' : null)
@@ -55,5 +64,7 @@
     </div>
     <ProjectNotice error={error} />
-    <div className="project-actions"><button className="auth-primary" type="submit" disabled={pending || disabled}>{pending ? t('Saving…') : t(submitLabel)}</button><button className="auth-secondary" type="button" disabled={pending} onClick={onCancel}>{t("Cancel")}</button></div>
+    {cancelFirst
+      ? <div className="project-actions project-actions--dialog"><button className="auth-secondary" type="button" disabled={pending} onClick={onCancel}>{t("Cancel")}</button><button className="auth-primary" type="submit" disabled={pending || disabled}>{pending ? t('Saving…') : t(submitLabel)}</button></div>
+      : <div className="project-actions"><button className="auth-primary" type="submit" disabled={pending || disabled}>{pending ? t('Saving…') : t(submitLabel)}</button><button className="auth-secondary" type="button" disabled={pending} onClick={onCancel}>{t("Cancel")}</button></div>}
   </form>
 }
````

## web/src/features/project-management/ProjectCreateForm.jsx

````diff
---
+++
@@ -1,9 +1,19 @@
-import { useState } from 'react'
+import { useLayoutEffect, useRef, useState } from 'react'
 import { ProjectNameForm } from './ProjectControls.jsx'
 import { useProjectWrite } from './useProjectRequests.js'
+import { Symbol } from '../../components/Symbol.jsx'
 import { t } from '../../i18n/i18n.js'

+// Name-only Create Project dialog (03 · Projects Portfolio). The organization and creator membership are
+// assigned by the server; the form keeps the existing validation, pending and denial handling.
 export function ProjectCreateForm({ api, onCreated, onCancel, onDenied }) {
   const [name, setName] = useState(''); const write = useProjectWrite()
+  const dialog = useRef(null)
+  // Opened in a layout effect, before the name field's own autofocus effect, so focus lands in the field.
+  useLayoutEffect(() => {
+    const element = dialog.current
+    element.showModal()
+    return () => element.close()
+  }, [])
   async function submit(value) {
     const result = await write.run(signal => api.create(value, signal))
@@ -11,6 +21,14 @@
     else if ([403, 404].includes(result.error?.status)) onDenied(result.error)
   }
-  return <section className="project-panel" aria-labelledby="create-project-title"><h2 id="create-project-title">{t("Create Project")}</h2><p className="project-hint">{t("Your organization and creator membership are assigned by BuildPro.")}</p>
-    <ProjectNameForm value={name} onChange={setName} onSubmit={submit} onCancel={onCancel} pending={write.pending} error={write.error} submitLabel={t("Create Project")} />
-  </section>
+  return <dialog ref={dialog} className="project-dialog" aria-labelledby="create-project-title" aria-describedby="create-project-hint"
+    onCancel={event => { event.preventDefault(); if (!write.pending) onCancel() }}>
+    <header className="project-dialog__header">
+      <div>
+        <h2 id="create-project-title">{t("Create New Project")}</h2>
+        <p className="project-hint" id="create-project-hint">{t("Only the project name is required to initialize an active workspace. Your organization and creator membership are assigned by BuildPro.")}</p>
+      </div>
+      <button type="button" className="project-dialog__close" aria-label={t("Close")} disabled={write.pending} onClick={onCancel}><Symbol name="close" size={18} /></button>
+    </header>
+    <ProjectNameForm value={name} onChange={setName} onSubmit={submit} onCancel={onCancel} pending={write.pending} error={write.error} submitLabel={t("Create Project")} cancelFirst />
+  </dialog>
 }
````

## web/src/features/project-management/ProjectDetailPage.jsx

````diff
---
+++
@@ -1,36 +1,35 @@
 import { RecordImage } from '../../components/RecordImage.jsx'
-import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
+import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
 import { followLink, newConversationPath } from '../../app/navigation.js'
-import { ProjectConfirm, ProjectDate, ProjectFailure, ProjectLoading, ProjectNameForm, ProjectNotice, ProjectStatus } from './ProjectControls.jsx'
+import { ProjectConfirm, ProjectDate, ProjectFailure, ProjectLoading, ProjectNameForm, ProjectNotice } from './ProjectControls.jsx'
 import { ProjectMembers } from './ProjectMembers.jsx'
 import { useProjectRead, useProjectWrite } from './useProjectRequests.js'
-import { t } from '../../i18n/i18n.js'
-import { WorkspaceActions } from '../../layouts/WorkspaceChrome.jsx'
-import { useWorkspacePageTitle } from '../../layouts/workspaceChromeContext.js'
-
-export function ProjectDetailPage({ api, projectId, manager, buyerRfqs, currentUserId, initial, onInitialUsed }) {
+import { roleLabel } from './projectValidation.js'
+import { createTaskApi, taskStatuses } from '../task-management/taskApi.js'
+import { createMaterialRequestApi } from '../material-requests/materialRequestApi.js'
+import { statusLabel as requestStatusLabel } from '../material-requests/materialRequestValidation.js'
+import { createRfqApi } from '../rfq-management/rfqApi.js'
+import { Symbol } from '../../components/Symbol.jsx'
+import { TopbarActions } from '../../layouts/PageChrome.jsx'
+import { usePageTrail } from '../../layouts/pageChromeContext.js'
+import { formatNumber, localDateFormat, t } from '../../i18n/i18n.js'
+
+// 04 · Project Details Workspace. Previews read the existing Project-scoped list APIs (first page only);
+// each failure stays inside its own card and never replaces the Project's state or error handling.
+export function ProjectDetailPage({ api, request, projectId, manager, buyerRfqs, currentUserId, initial, onInitialUsed }) {
   useEffect(() => { if (initial) onInitialUsed() }, [initial, onInitialUsed])
   const [editing, setEditing] = useState(false); const [draft, setDraft] = useState(''); const [confirmation, setConfirmation] = useState(null)
   const [message, setMessage] = useState(null); const write = useProjectWrite()
+  const [membersVersion, setMembersVersion] = useState(0)
   const renameButton = useRef(null); const title = useRef(null)
-  const restoreRenameFocus = useRef(false)
   const onError = useCallback(error => { if ([403, 404].includes(error.status)) { setConfirmation(null); setEditing(false); setDraft(''); setMessage(null) } }, [])
   const load = useCallback(signal => api.detail(projectId, signal), [api, projectId]); const read = useProjectRead(load, initial, onError)
-  useWorkspacePageTitle(read.status === 'ready' ? read.data.project.name : null)
   const denied = read.fail
-  useLayoutEffect(() => {
-    if (editing || write.pending || !restoreRenameFocus.current) return
-    restoreRenameFocus.current = false
-    renameButton.current?.focus()
-  }, [editing, write.pending])
-
+  const ready = read.status === 'ready'
+  usePageTrail([{ label: t("Projects"), href: '/projects', ariaLabel: t("Back to Projects") }, { label: ready ? read.data.project.name : t("Project details") }])
   async function rename(name) {
     const result = await write.run(signal => api.rename(projectId, name, read.data.etag, signal))
-    if (result.ok) {
-      restoreRenameFocus.current = true
-      read.replace(result.value)
-      setEditing(false)
-      setMessage('Project name saved.')
-    } else if (result.error) reconcile(result.error)
+    if (result.ok) { read.replace(result.value); setEditing(false); setMessage('Project name saved.') }
+    else if (result.error) reconcile(result.error)
   }
   function reconcile(error) {
@@ -44,30 +43,179 @@
     else if (result.error) reconcile(result.error)
   }
-  return <section className="projects-page">
-    <a className="project-text-link project-back" href="/projects" onClick={followLink}>{t("← Back to Projects")}</a>
+  const previews = useProjectPreviews(request, projectId, ready, buyerRfqs)
+  const team = useTeamPreview(api, projectId, ready && manager, membersVersion)
+  const project = read.data?.project
+  const count = value => value === undefined ? '—' : formatNumber(value)
+  return <section className="projects-page project-workspace">
+    <TopbarActions>
+      <a className="bp-topbar-action" href={newConversationPath('PROJECT', projectId)} onClick={followLink}><Symbol name="chat" size={18} /><span>{t("Project Messages")}</span></a>
+    </TopbarActions>
     {read.status === 'loading' && <ProjectLoading label={t("Project details")} />}
     {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
     {message && <ProjectNotice>{t(message)}</ProjectNotice>}
-    {!editing && read.status === 'ready' && <ProjectNotice error={write.error} />}
-    {write.error && read.status === 'ready' && <button className="auth-secondary" onClick={read.reload}>{t("Reload latest details")}</button>}
-    {read.status === 'ready' && <>
-      <header className="project-page-header project-hero"><div><ProjectStatus status={read.data.project.status} /><h1 ref={title} tabIndex={-1}>{read.data.project.name}</h1><p>{t("Created")}{' '}<ProjectDate value={read.data.project.createdAt} /></p></div>
-        {manager && read.data.project.status === 'ACTIVE' && <WorkspaceActions><div className="project-actions"><button ref={renameButton} className="auth-secondary" disabled={write.pending || editing} onClick={() => { write.clear(); setDraft(read.data.project.name); setEditing(true); setMessage(null) }}>{t("Rename Project")}</button><button className="auth-primary" disabled={write.pending || editing} onClick={() => { write.clear(); setConfirmation({ etag: read.data.etag, name: read.data.project.name }) }}>{t("Complete Project")}</button></div></WorkspaceActions>}
-      </header>
-      <RecordImage kind="projects" id={projectId} className="bp-record-photo" alt={t('Project image')}
-        edit={manager && read.data.project.status === 'ACTIVE' && !editing && !write.pending} onChanged={read.reload} />
-      <ul className="project-areas" aria-label={t("Project workspace areas")}>
-        <li><a className="project-text-link" href={`/projects/${projectId}/tasks`} onClick={followLink}>{t("Tasks")}{' '}<span className="directional-arrow" aria-hidden="true">→</span></a></li>
-        <li><a className="project-text-link" href={`/projects/${projectId}/material-requests`} onClick={followLink}>{t("Material Requests")}{' '}<span className="directional-arrow" aria-hidden="true">→</span></a></li>
-        <li><a className="project-text-link" href={newConversationPath('PROJECT', projectId)} onClick={followLink}>{t("Start conversation")}</a></li>
-        {buyerRfqs && <li><a className="project-text-link" href={`/projects/${projectId}/rfqs`} onClick={followLink}>{t("Requests for Quotation")}{' '}<span className="directional-arrow" aria-hidden="true">→</span></a></li>}
-        {manager && <li><a className="project-text-link" href={`/projects/${projectId}/team`} onClick={followLink}>{t("Project Team")}</a></li>}
-        {manager && <li><a className="project-text-link" href={`/projects/${projectId}/approvals`} onClick={followLink}>{t("Approval Center")}</a></li>}
-      </ul>
-      {read.data.project.status === 'COMPLETED' && <p className="project-readonly">{t("This Project is completed. Its business details are read-only.")}</p>}
-      {editing && manager && read.data.project.status === 'ACTIVE' && <section className="project-panel"><h2>{t("Rename Project")}</h2><ProjectNameForm label={t("New Project name")} value={draft} onChange={setDraft} onSubmit={rename} onCancel={() => { setEditing(false); write.clear(); requestAnimationFrame(() => renameButton.current?.focus()) }} pending={write.pending} error={write.error} submitLabel={t("Save name")} /></section>}
-      {manager ? <ProjectMembers api={api} projectId={projectId} currentUserId={currentUserId} onDenied={denied} /> : <p className="project-readonly">{t("You have read-only access to this Project.")}</p>}
+    {!editing && ready && <ProjectNotice error={write.error} />}
+    {write.error && ready && <button className="auth-secondary" onClick={read.reload}>{t("Reload latest details")}</button>}
+    {ready && <>
+      <section className="pw-hero" aria-labelledby="project-title">
+        <svg className="pw-hero__pattern" viewBox="0 0 400 260" fill="none" aria-hidden="true" focusable="false"><path d="M60 260V60L200 20L340 60V260" stroke="#E6AE55" strokeWidth="1.2" /><line x1="200" y1="20" x2="200" y2="260" stroke="#DBF7F0" strokeWidth="0.8" /></svg>
+        <div className="pw-hero__top">
+          <div className="pw-hero__heading">
+            <div className="pw-hero__meta">
+              <span className={`pw-hero__status pw-hero__status--${project.status.toLowerCase()}`}>{project.status === 'ACTIVE' ? t('Active') : t('Completed')}</span>
+              <span className="pw-hero__mono">{t("Created")} <ProjectDate value={project.createdAt} /></span>
+            </div>
+            <h1 ref={title} tabIndex={-1} id="project-title">{project.name}</h1>
+          </div>
+          {manager && project.status === 'ACTIVE' && <div className="pw-hero__actions">
+            <button ref={renameButton} className="pw-hero__button" disabled={write.pending || editing} onClick={() => { write.clear(); setDraft(project.name); setEditing(true); setMessage(null) }}><Symbol name="edit" size={18} /><span>{t("Rename Project")}</span></button>
+            <button className="pw-hero__button pw-hero__button--accent" disabled={write.pending || editing} onClick={() => { write.clear(); setConfirmation({ etag: read.data.etag, name: project.name }) }}><Symbol name="taskAlt" size={18} /><span>{t("Complete Project")}</span></button>
+          </div>}
+        </div>
+        <dl className="pw-hero__summary">
+          <div><dt>{t("Project Tasks")}</dt><dd>{count(previews.tasks.data?.page.totalItems)}</dd></div>
+          <div><dt>{t("Material Requests")}</dt><dd>{count(previews.requests.data?.page.totalItems)}</dd></div>
+          {buyerRfqs && <div><dt>{t("Project RFQs")}</dt><dd>{count(previews.rfqs.data?.page.totalItems)}</dd></div>}
+        </dl>
+      </section>
+      <RecordImage kind="projects" id={projectId} className="bp-record-photo" alt={t('Project image')} edit={!editing && !write.pending} onChanged={read.reload} />
+      <nav className="pw-tabs" aria-label={t("Project workspace areas")}>
+        <a href={`/projects/${projectId}`} aria-current="page" onClick={followLink}>{t("Overview")}</a>
+        <a href={`/projects/${projectId}/tasks`} onClick={followLink}>{t('Tasks ({count})', { count: count(previews.tasks.data?.page.totalItems) })}</a>
+        <a href={`/projects/${projectId}/material-requests`} onClick={followLink}>{t('Material Requests ({count})', { count: count(previews.requests.data?.page.totalItems) })}</a>
+        {buyerRfqs && <a href={`/projects/${projectId}/rfqs`} onClick={followLink}>{t('RFQs ({count})', { count: count(previews.rfqs.data?.page.totalItems) })}</a>}
+        {manager && <a href={`/projects/${projectId}/approvals`} onClick={followLink}>{t("Approval Center")}</a>}
+        {manager && <a href={`/projects/${projectId}/team`} onClick={followLink}>{t('Team ({count})', { count: count(team.data?.page.totalItems) })}</a>}
+      </nav>
+      {project.status === 'COMPLETED' && <p className="project-readonly">{t("This Project is completed. Its business details are read-only.")}</p>}
+      {editing && manager && project.status === 'ACTIVE' && <section className="project-panel"><h2>{t("Rename Project")}</h2><ProjectNameForm label={t("New Project name")} value={draft} onChange={setDraft} onSubmit={rename} onCancel={() => { setEditing(false); write.clear(); requestAnimationFrame(() => renameButton.current?.focus()) }} pending={write.pending} error={write.error} submitLabel={t("Save name")} /></section>}
+      <div className="pw-overview">
+        <div className="pw-overview__main">
+          <RequestsPreview read={previews.requests} projectId={projectId} manager={manager} />
+          {buyerRfqs && <RfqPreview read={previews.rfqs} projectId={projectId} />}
+        </div>
+        <div className="pw-overview__side">
+          <TeamCard manager={manager} team={team} projectId={projectId} />
+          <TasksPreview read={previews.tasks} projectId={projectId} />
+        </div>
+      </div>
+      {manager ? <div id="pw-team"><ProjectMembers api={api} projectId={projectId} currentUserId={currentUserId} onDenied={denied} onChanged={() => setMembersVersion(value => value + 1)} /></div> : null}
     </>}
     {confirmation && <ProjectConfirm title={t("Complete Project?")} confirmLabel={t("Confirm completion")} pending={write.pending} onConfirm={complete} onCancel={() => setConfirmation(null)}><p>{t('Complete {name}? Its name and business details will become read-only. This action cannot be reversed.', { name: confirmation.name })}</p><p>{t("You can still manage Project membership.")}</p></ProjectConfirm>}
   </section>
 }
+
+// First-page previews for the Project's Tasks, Material Requests and RFQs through their existing APIs.
+function useProjectPreviews(request, projectId, ready, buyerRfqs) {
+  const apis = useMemo(() => ({ tasks: createTaskApi(request), requests: createMaterialRequestApi(request), rfqs: createRfqApi(request) }), [request])
+  const tasks = usePreview(useCallback(signal => apis.tasks.list(projectId, { page: 1, pageSize: 3 }, signal), [apis, projectId]), ready)
+  const requests = usePreview(useCallback(signal => apis.requests.list(projectId, { page: 1, pageSize: 3 }, signal), [apis, projectId]), ready)
+  const rfqs = usePreview(useCallback(signal => apis.rfqs.buyerList(projectId, 1, signal), [apis, projectId]), ready && buyerRfqs)
+  return { tasks, requests, rfqs }
+}
+
+function useTeamPreview(api, projectId, enabled, version) {
+  return usePreview(useCallback(signal => api.members(projectId, { page: 1, pageSize: 4 }, signal), [api, projectId]), enabled, version)
+}
+
+// Results are tagged with the loader and version that produced them, so a stale response never shows as current.
+function usePreview(load, enabled, version = 0) {
+  const [state, setState] = useState({ owner: null, version: -1, status: 'idle', data: null })
+  useEffect(() => {
+    if (!enabled) return undefined
+    const controller = new AbortController()
+    load(controller.signal).then(data => { if (!controller.signal.aborted) setState({ owner: load, version, status: 'ready', data }) },
+      error => { if (!controller.signal.aborted && error.name !== 'AbortError') setState({ owner: load, version, status: 'error', data: null }) })
+    return () => controller.abort()
+  }, [load, enabled, version])
+  if (!enabled) return { status: 'idle', data: null }
+  if (state.owner !== load) return { status: 'loading', data: null }
+  // A refresh after a membership change keeps the previous roster visible until the new page arrives.
+  return state.version === version ? state : { ...state, status: 'loading' }
+}
+
+function PreviewCard({ id, title, subtitle, link, children }) {
+  return <section className="pw-card" aria-labelledby={id}>
+    <header className="pw-card__header">
+      <div><h2 id={id}>{title}</h2>{subtitle && <p>{subtitle}</p>}</div>
+      {link}
+    </header>
+    {children}
+  </section>
+}
+
+function PreviewState({ read, empty, unavailable }) {
+  if (read.status === 'loading' && !read.data) return <p className="pw-card__empty" aria-busy="true">{t("Loading…")}</p>
+  if (read.status === 'error') return <p className="pw-card__empty">{unavailable}</p>
+  if (read.data && !read.data.data.length) return <p className="pw-card__empty">{empty}</p>
+  return null
+}
+
+const dayFormat = localDateFormat({ dateStyle: 'medium', timeZone: 'UTC' })
+const day = value => dayFormat.format(new Date(value + 'T00:00:00Z'))
+const requestTone = { PENDING_APPROVAL: 'warning', APPROVED: 'success', MODIFICATION_REQUESTED: 'error', REJECTED: 'error', DRAFT: 'neutral' }
+
+function RequestsPreview({ read, projectId, manager }) {
+  return <PreviewCard id="project-requests-preview" title={t("Material Requests")} subtitle={t("Latest requests in this Project")}
+    link={<a className="pw-card__link" href={`/projects/${projectId}/material-requests`} onClick={followLink}><span>{t("Manage Requests")}</span><Symbol name="arrowForward" size={16} /></a>}>
+    <PreviewState read={read} empty={t("No Material Requests yet.")} unavailable={t("Material Requests are unavailable here. Open Manage Requests to try again.")} />
+    {read.data?.data.length > 0 && <ul className="pw-rows">{read.data.data.map(row => {
+      const review = manager && row.status === 'PENDING_APPROVAL'
+      return <li key={row.materialRequestId}>
+        <div className="pw-row__text">
+          <span className={`pw-pill pw-pill--${requestTone[row.status] ?? 'neutral'}`}>{t(requestStatusLabel(row.status))}</span>
+          <span className="pw-row__detail">{t('Requested by {name}', { name: row.requestedByName })} · {t(row.itemCount === 1 ? '{count} item' : '{count} items', { count: formatNumber(row.itemCount) })}{row.requiredDate && <> · {t("Required")} <time dateTime={row.requiredDate}>{day(row.requiredDate)}</time></>}</span>
+        </div>
+        <a className={`pw-row__action${review ? ' pw-row__action--primary' : ''}`} href={`/material-requests/${row.materialRequestId}`} onClick={followLink}
+          aria-label={t('Open Material Request from {name}', { name: row.requestedByName })}>{review ? t("Review") : t("View Detail")}</a>
+      </li>
+    })}</ul>}
+  </PreviewCard>
+}
+
+const rfqLabels = { DRAFT: 'Draft', ISSUED: 'Issued', CANCELLED: 'Cancelled' }
+const rfqTone = { ISSUED: 'success', DRAFT: 'neutral', CANCELLED: 'error' }
+const deadlineFormat = localDateFormat({ dateStyle: 'medium' })
+function RfqPreview({ read, projectId }) {
+  return <PreviewCard id="project-rfqs-preview" title={t("Project RFQs")} subtitle={t("Active and draft requests for quotation")}
+    link={<a className="pw-card__link" href={`/projects/${projectId}/rfqs`} onClick={followLink}><span>{t("Manage RFQs")}</span><Symbol name="arrowForward" size={16} /></a>}>
+    <PreviewState read={read} empty={t("No RFQs yet.")} unavailable={t("RFQs are unavailable here. Open Manage RFQs to try again.")} />
+    {read.data?.data.length > 0 && <ul className="pw-rows">{read.data.data.slice(0, 3).map(rfq => <li key={rfq.rfqId}>
+      <div className="pw-row__text">
+        <span className="pw-row__line"><span className={`pw-pill pw-pill--${rfqTone[rfq.status]}`}>{t(rfqLabels[rfq.status])}</span><span className="pw-mono">{rfq.currencyCode}</span></span>
+        <h3><bdi>{rfq.title}</bdi></h3>
+        <span className="pw-mono">{t("Submission Deadline")}: <time dateTime={rfq.submissionDeadline}>{deadlineFormat.format(new Date(rfq.submissionDeadline))}</time></span>
+      </div>
+      <a className="pw-row__action" href={`/rfqs/${rfq.rfqId.toLowerCase()}`} onClick={followLink} aria-label={t('Open RFQ {title}', { title: rfq.title })}>{t("Open RFQ")}</a>
+    </li>)}</ul>}
+  </PreviewCard>
+}
+
+const taskTone = { NOT_STARTED: 'neutral', IN_PROGRESS: 'warning', COMPLETED: 'success' }
+function TasksPreview({ read, projectId }) {
+  return <PreviewCard id="project-tasks-preview" title={t("Recent Tasks")}
+    link={<a className="pw-card__link" href={`/projects/${projectId}/tasks`} onClick={followLink}><span>{t("All Tasks")}</span><Symbol name="arrowForward" size={16} /></a>}>
+    <PreviewState read={read} empty={t("No Tasks yet.")} unavailable={t("Tasks are unavailable here. Open All Tasks to try again.")} />
+    {read.data?.data.length > 0 && <ul className="pw-task-cards">{read.data.data.map(task => <li key={task.taskId}>
+      <a href={`/tasks/${task.taskId}`} onClick={followLink}>
+        <span className={`pw-pill pw-pill--${taskTone[task.status]}`}>{t(taskStatuses[task.status])}</span>
+        <bdi className="pw-task-cards__title">{task.title}</bdi>
+        <span className="pw-row__detail">{task.assigneeName ? t('Assigned: {name}', { name: task.assigneeName }) : t("Unassigned")}{task.dueDate && <> · {t("Due")} <time dateTime={task.dueDate}>{day(task.dueDate)}</time></>}</span>
+      </a>
+    </li>)}</ul>}
+  </PreviewCard>
+}
+
+const initials = name => (name ?? '').trim().split(/\s+/).filter(Boolean).slice(0, 2).map(part => part[0].toUpperCase()).join('') || '·'
+function TeamCard({ manager, team, projectId }) {
+  return <PreviewCard id="pw-team-preview" title={t("Project Team")}
+    link={manager ? <a className="pw-card__link" href={`/projects/${projectId}/team`} onClick={followLink}><span>{t("Team Directory")}</span></a> : null}>
+    {manager ? <>
+      <PreviewState read={team} empty={t("No members yet.")} unavailable={t("Members are unavailable here. Use Manage Members to try again.")} />
+      {team.data?.data.length > 0 && <ul className="pw-team" aria-label={t("Project team")}>{team.data.data.map((member, index) => <li key={member.userId}>
+        <span className={`pw-team__avatar pw-team__avatar--${index === 0 ? 'primary' : member.buyerRoles.includes('PROCUREMENT_OFFICER') ? 'accent' : 'soft'}`} aria-hidden="true">{initials(member.fullName)}</span>
+        <span className="pw-team__person"><bdi className="pw-team__name">{member.fullName}</bdi>
+          <span className="pw-mono">{member.buyerRoles.map(role => t(roleLabel(role))).join(' · ')} · {t("Joined")} <ProjectDate value={member.joinedAt} /></span></span>
+      </li>)}</ul>}
+    </> : <p className="project-readonly">{t("You have read-only access to this Project.")}</p>}
+  </PreviewCard>
+}
````

## web/src/features/project-management/ProjectListPage.jsx

````diff
---
+++
@@ -1,62 +1,123 @@
-import { useCallback, useRef, useState } from 'react'
+import { useCallback, useEffect, useRef, useState } from 'react'
 import { followLink } from '../../app/navigation.js'
 import { ProjectCreateForm } from './ProjectCreateForm.jsx'
-import { ProjectDate, ProjectFailure, ProjectFilters, ProjectLoading, ProjectPagination, ProjectStatus } from './ProjectControls.jsx'
+import { PageSizeSelect, ProjectDate, ProjectFailure, ProjectFilters, ProjectLoading, ProjectPagination } from './ProjectControls.jsx'
 import { useProjectRead } from './useProjectRequests.js'
-import { t } from '../../i18n/i18n.js'
-import { Icon } from '../../components/Icon.jsx'
+import { formatNumber, t } from '../../i18n/i18n.js'
+import { Symbol } from '../../components/Symbol.jsx'
+import { ProjectCover } from '../../components/ArchitecturalImage.jsx'
 import { EmptyState } from '../../components/EmptyState.jsx'
-import { WorkspaceActions } from '../../layouts/WorkspaceChrome.jsx'
+import { TopbarActions } from '../../layouts/PageChrome.jsx'
+import { usePageTrail } from '../../layouts/pageChromeContext.js'

+// A one-shot "create" intent may arrive from another page's New Project action (history state only).
+const createIntent = () => Boolean(history.state?.createProject)
+
+// 03 · Projects Portfolio: gallery (featured editorial card + supporting cards) or compact list.
 export function ProjectListPage({ api, manager, onCreated }) {
   const [query, setQuery] = useState({ search: '', status: '', page: 1, pageSize: 25, direction: 'asc' })
-  const [creating, setCreating] = useState(false); const createButton = useRef(null)
-  const [view, setView] = useState('list')
+  const [view, setView] = useState('gallery')
+  const [creating, setCreating] = useState(() => manager && createIntent()); const createButton = useRef(null)
   const load = useCallback(signal => api.list(query, signal), [api, query]); const onError = useCallback(error => { if ([403, 404].includes(error.status)) setCreating(false) }, [])
   const read = useProjectRead(load, null, onError)
+  usePageTrail([{ workspace: true }, { label: t("Projects Portfolio") }])
+  useEffect(() => { if (createIntent()) history.replaceState(null, '', location.pathname) }, [])
   function cancelCreate() { setCreating(false); requestAnimationFrame(() => createButton.current?.focus()) }
-  return <section className="projects-page" aria-labelledby="projects-title">
-    <header className="project-page-header"><div><span className="eyebrow">{t("Workspace")}</span><h1 id="projects-title">{t("Projects")}</h1><p>{manager ? t('Manage your organization’s Projects and team access.') : t('Projects shared with you by your organization.')}</p></div>
-      {manager && ![403, 404].includes(read.error?.status) && <WorkspaceActions>
-        <button type="button" ref={createButton} className="auth-primary" disabled={creating} onClick={() => setCreating(true)}>{t("New Project")}</button>
-      </WorkspaceActions>}
+  const ready = read.status === 'ready'
+  const rows = ready ? read.data.data : []
+  const page = ready ? read.data.page : null
+  const first = page && page.totalItems ? (page.number - 1) * page.size + 1 : 0
+  const last = page ? Math.min(page.totalItems, (page.number - 1) * page.size + rows.length) : 0
+  return <section className="projects-page portfolio" aria-labelledby="projects-title">
+    {manager && ![403, 404].includes(read.error?.status) && <TopbarActions>
+      <button ref={createButton} type="button" className="bp-topbar-action" disabled={creating} onClick={() => setCreating(true)}><Symbol name="add" size={18} /><span>{t("New Project")}</span></button>
+    </TopbarActions>}
+    <header className="portfolio-header">
+      <div className="portfolio-header__title">
+        <p className="portfolio-eyebrow">{t("Authorized Portfolio")}{ready && <> · <span role="status">{t(page.totalItems === 1 ? '{count} Project available' : '{count} Projects available', { count: page.totalItems })}</span></>}</p>
+        <h1 id="projects-title">{t("Projects Portfolio")}</h1>
+        <p className="sr-only">{manager ? t('Manage your organization’s Projects and team access.') : t('Projects shared with you by your organization.')}</p>
+      </div>
+      <div className="portfolio-controls">
+        <ProjectFilters label={t("Projects")} projectList toolbar query={query} onChange={setQuery} />
+        <div className="portfolio-views" role="group" aria-label={t("View mode")}>
+          <button type="button" aria-pressed={view === 'gallery'} onClick={() => setView('gallery')}><Symbol name="gridView" size={16} /><span>{t("Gallery")}</span></button>
+          <button type="button" aria-pressed={view === 'list'} onClick={() => setView('list')}><Symbol name="viewList" size={16} /><span>{t("List")}</span></button>
+        </div>
+        <button type="button" className="portfolio-refresh" onClick={read.reload} aria-label={t("Refresh Projects")} title={t("Refresh Projects")}><Symbol name="refresh" size={18} /></button>
+      </div>
     </header>
     {creating && manager && <ProjectCreateForm api={api} onCreated={onCreated} onCancel={cancelCreate} onDenied={error => { setCreating(false); read.fail(error) }} />}
-    <div className="project-panel"><ProjectFilters label={t("Projects")} projectList query={query} onChange={setQuery} /><button className="project-refresh" onClick={read.reload}>{t("Refresh Projects")}</button>
-      {read.status === 'loading' && <ProjectLoading />}
-      {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
-      {read.status === 'ready' && <>
-        <div className="project-view-toolbar">
-          <p className="project-result-count" role="status">{t(read.data.page.totalItems === 1 ? '{count} Project available' : '{count} Projects available', { count: read.data.page.totalItems })}</p>
-          <div className="project-view-switch" role="group" aria-label={t("Project view")}>
-            <button type="button" className="auth-secondary" aria-pressed={view === 'gallery'} onClick={() => setView('gallery')}>{t("Gallery")}</button>
-            <button type="button" className="auth-secondary" aria-pressed={view === 'list'} onClick={() => setView('list')}>{t("List")}</button>
-          </div>
+    {read.status === 'loading' && <div className="portfolio-state"><ProjectLoading /></div>}
+    {read.status === 'error' && <div className="portfolio-state"><ProjectFailure error={read.error} onRetry={read.reload} /></div>}
+    {ready && <>
+      {rows.length === 0 ? <div className="portfolio-empty"><EmptyState as="h2" variant={query.search || query.status ? 'search' : 'records'} title={t("No Projects found")} message={query.search || query.status ? t('Try another search or status filter.') : manager ? t('Create a Project to start managing your team’s access.') : t('Projects will appear when you are added as a member.')} /></div>
+        : view === 'gallery' ? <Gallery projects={rows} manager={manager} /> : <ProjectTable projects={rows} />}
+      <footer className="portfolio-footer">
+        <span className="portfolio-mono">{page.totalItems ? t('Showing {from}–{to} of {total} projects', { from: formatNumber(first), to: formatNumber(last), total: formatNumber(page.totalItems) }) : t('Showing 0 projects')}</span>
+        <div className="portfolio-footer__controls">
+          <PageSizeSelect query={query} onChange={setQuery} />
+          <ProjectPagination page={page} onPage={number => setQuery(previous => ({ ...previous, page: number }))} label={t("Projects")} />
         </div>
-        {read.data.data.length ? (view === 'gallery' ? <ProjectGallery projects={read.data.data} /> : <div className="bp-table-wrap"><table className="bp-table bp-table--stack" aria-label={t("Projects")}>
-          <thead><tr><th scope="col">{t("Project")}</th><th scope="col">{t("Status")}</th><th scope="col">{t("Created")}</th><th scope="col" className="bp-table__action">{t("Action")}</th></tr></thead>
-          <tbody>{read.data.data.map(project => <tr key={project.projectId} className={`bp-row--${project.status.toLowerCase()}`}>
-            <th scope="row" data-label={t("Project")}><span className="bp-table__lead"><span className="bp-thumb" aria-hidden="true"><Icon name="building" size={18} /></span><a className="bp-table__title" href={`/projects/${project.projectId}`} onClick={followLink}><bdi>{project.name}</bdi></a></span></th>
-            <td data-label={t("Status")}><ProjectStatus status={project.status} /></td>
-            <td data-label={t("Created")}><ProjectDate value={project.createdAt} /></td>
-            <td className="bp-table__action"><a className="bp-row-action" href={`/projects/${project.projectId}`} onClick={followLink} aria-label={t('Open {name}', { name: project.name })}>{t("Open Project")}{' '}<span className="directional-arrow" aria-hidden="true">›</span></a></td>
-          </tr>)}</tbody>
-        </table></div>) : <EmptyState as="h2" variant={query.search || query.status ? 'search' : 'records'} title={t("No Projects found")} message={query.search || query.status ? t('Try another search or status filter.') : manager ? t('Create a Project to start managing your team’s access.') : t('Projects will appear when you are added as a member.')} />}
-        <ProjectPagination page={read.data.page} onPage={page => setQuery(previous => ({ ...previous, page }))} label={t("Projects")} />
-      </>}
-    </div>
+      </footer>
+    </>}
   </section>
 }

-function ProjectGallery({ projects }) {
-  return <ul className="project-gallery" aria-label={t("Project gallery")}>
-    {projects.map(project => <li key={project.projectId} className="project-gallery__card">
-      <div className="project-gallery__art" aria-hidden="true"><Icon name="building" size={40} /></div>
-      <div className="project-gallery__body">
-        <ProjectStatus status={project.status} />
-        <h2><a href={'/projects/' + project.projectId} onClick={followLink}><bdi>{project.name}</bdi></a></h2>
-        <ProjectDate value={project.createdAt} />
+function StatusChip({ status }) {
+  return <span className={`portfolio-status portfolio-status--${status.toLowerCase()}`}>{status === 'ACTIVE' && <span className="portfolio-status__dot" aria-hidden="true" />}{status === 'ACTIVE' ? t('Active') : t('Completed')}</span>
+}
+
+function Gallery({ projects, manager }) {
+  const [featured, ...others] = projects
+  const href = project => `/projects/${project.projectId}`
+  return <div className="portfolio-gallery">
+    <article className="portfolio-featured">
+      <div className="portfolio-featured__media">
+        <ProjectCover projectId={featured.projectId} className="portfolio-cover" sizes="(max-width: 1023px) 100vw, 760px" priority />
+        <span className="portfolio-illustrative">{t("Illustrative Cover")}</span>
       </div>
-    </li>)}
-  </ul>
+      <div className="portfolio-featured__body">
+        <div className="portfolio-featured__text">
+          <StatusChip status={featured.status} />
+          <h2><a href={href(featured)} onClick={followLink}>{featured.name}</a></h2>
+          <p className="portfolio-mono portfolio-mono--md">{t("Created")} <ProjectDate value={featured.createdAt} /></p>
+        </div>
+        <div className="portfolio-featured__footer">
+          <span className="portfolio-note">{manager ? t("Authorized Manager Workspace") : t("Shared with you")}</span>
+          <a className="portfolio-button" href={href(featured)} onClick={followLink} aria-label={t('Open {name}', { name: featured.name })}><span>{t("Open Workspace")}</span><Symbol name="arrowForward" size={18} /></a>
+        </div>
+      </div>
+    </article>
+    {others.length > 0 && <ul className="portfolio-cards" aria-label={t("Projects")}>
+      {others.map(project => <li key={project.projectId}><article className={`portfolio-card portfolio-card--${project.status.toLowerCase()}`}>
+        <div className="portfolio-card__media">
+          <ProjectCover projectId={project.projectId} className="portfolio-cover" sizes="(max-width: 767px) 100vw, (max-width: 1279px) 50vw, 420px" />
+          <StatusChip status={project.status} />
+        </div>
+        <div className="portfolio-card__body">
+          <div className="portfolio-card__text">
+            <h3><a href={href(project)} onClick={followLink}>{project.name}</a></h3>
+            <span className="portfolio-mono">{t("Created")} <ProjectDate value={project.createdAt} /></span>
+          </div>
+          <div className="portfolio-card__footer">
+            <span className="portfolio-mono portfolio-illustrative-note">{t("Illustrative Cover")}</span>
+            <a className="portfolio-link" href={href(project)} onClick={followLink} aria-label={t('Open {name}', { name: project.name })}><span>{t("Open Workspace")}</span><Symbol name="arrowForward" size={16} /></a>
+          </div>
+        </div>
+      </article></li>)}
+    </ul>}
+  </div>
 }
+
+function ProjectTable({ projects }) {
+  return <div className="bp-table-wrap portfolio-table"><table className="bp-table bp-table--stack" aria-label={t("Projects")}>
+    <thead><tr><th scope="col">{t("Project Name")}</th><th scope="col">{t("Status")}</th><th scope="col">{t("Created")}</th><th scope="col" className="bp-table__action">{t("Action")}</th></tr></thead>
+    <tbody>{projects.map(project => <tr key={project.projectId} className={`bp-row--${project.status.toLowerCase()}`}>
+      <th scope="row" data-label={t("Project Name")}><a className="bp-table__title" href={`/projects/${project.projectId}`} onClick={followLink}>{project.name}</a></th>
+      <td data-label={t("Status")}><StatusChip status={project.status} /></td>
+      <td data-label={t("Created")} className="portfolio-mono portfolio-mono--md"><ProjectDate value={project.createdAt} /></td>
+      <td className="bp-table__action"><a className="portfolio-link" href={`/projects/${project.projectId}`} onClick={followLink} aria-label={t('Open {name}', { name: project.name })}>{t("Open Workspace")}</a></td>
+    </tr>)}</tbody>
+  </table></div>
+}
````

## web/src/features/project-management/ProjectMembers.jsx

````diff
---
+++
@@ -6,5 +6,5 @@
 const defaults = () => ({ search: '', page: 1, pageSize: 25, direction: 'asc' })

-export function ProjectMembers({ api, projectId, currentUserId, onDenied }) {
+export function ProjectMembers({ api, projectId, currentUserId, onDenied, onChanged }) {
   const [query, setQuery] = useState(defaults); const [adding, setAdding] = useState(false); const [version, setVersion] = useState(0)
   const heading = useRef(null)
@@ -13,5 +13,5 @@
   const read = useProjectRead(load, null, undefined, version); const write = useProjectWrite()
   useEffect(() => { if ([403, 404].includes(read.error?.status)) onDenied(read.error) }, [read.error, onDenied])
-  function changed(text) { setMessage(text); setQuery(previous => ({ ...previous, page: 1 })); setVersion(previous => previous + 1) }
+  function changed(text) { setMessage(text); setQuery(previous => ({ ...previous, page: 1 })); setVersion(previous => previous + 1); onChanged?.() }
   async function remove() {
     const member = confirmation
````

## web/src/i18n/LanguageSwitcher.jsx

````diff
---
+++
@@ -1,3 +1,7 @@
 import { LANGUAGES, setLanguage, t, useLanguage } from './i18n.js'
+import { Symbol } from '../components/Symbol.jsx'
+
+// Short visible labels follow the "EN / العربية" design; each option's accessible name is the language's own name.
+const shortNames = { en: 'EN' }

 // Accessible two-option switch: each option is labelled in its own language and exposes its pressed state.
@@ -6,8 +10,10 @@
   return (
     <div className={`language-switcher ${className}`.trim()} role="group" aria-label={t('Language')}>
-      {Object.entries(LANGUAGES).map(([code, { name }]) => (
-        <button key={code} type="button" lang={code} className="language-switcher__option"
-          aria-pressed={language === code} onClick={() => setLanguage(code)}>{name}</button>
-      ))}
+      <Symbol name="translate" size={16} className="language-switcher__icon" />
+      {Object.entries(LANGUAGES).map(([code, { name }], index) => <span key={code} className="language-switcher__item">
+        {index > 0 && <span className="language-switcher__divider" aria-hidden="true">/</span>}
+        <button type="button" lang={code} className="language-switcher__option" aria-label={shortNames[code] ? name : undefined}
+          aria-pressed={language === code} onClick={() => setLanguage(code)}>{shortNames[code] ?? name}</button>
+      </span>)}
     </div>
   )
````

## web/src/i18n/ar.js

````diff
---
+++
@@ -1,19 +1,19 @@
+import { managerArabic } from './ar.manager.js'
+import { siteArabic } from './ar.site.js'
 import { adminArabic } from './ar.admin.js'
 import { procurementArabic } from './ar.procurement.js'
-import { siteArabic } from './ar.site.js'
-import { managerArabic } from './ar.manager.js'
 // Arabic translations keyed by the English source text (Modern Standard Arabic, procurement terminology).
 // Product names (BuildPro) and technical standards (ISO 4217, SKU codes) are intentionally kept.
 export const arabic = {
   "Image preview": "معاينة الصورة",
-  "Choose image": "اختيار صورة",
-  "Choose replacement": "اختيار صورة بديلة",
+  "Choose image": "اختر صورة",
+  "Choose replacement": "اختر صورة بديلة",
   "Save image": "حفظ الصورة",
   "Cancel preview": "إلغاء المعاينة",
   "Remove image": "إزالة الصورة",
-  "Choose a JPEG or PNG image up to 5 MB.": "اختر صورة بتنسيق JPEG أو PNG بحجم لا يتجاوز 5 ميغابايت.",
-  "Choose a JPEG or PNG image up to 5 MB and 4096 × 4096 pixels.": "اختر صورة بتنسيق JPEG أو PNG بحجم لا يتجاوز 5 ميغابايت وأبعاد لا تتجاوز 4096 × 4096 بكسل.",
-  "The image changed. Review it before trying again.": "تغيّرت الصورة. راجعها قبل المحاولة مجددًا.",
-  "The image could not be saved. Try again.": "تعذّر حفظ الصورة. حاول مجددًا.",
+  "Choose a JPEG or PNG image up to 5 MB.": "اختر صورة JPEG أو PNG لا يتجاوز حجمها 5 ميغابايت.",
+  "Choose a JPEG or PNG image up to 5 MB and 4096 × 4096 pixels.": "اختر صورة JPEG أو PNG لا يتجاوز حجمها 5 ميغابايت وأبعادها 4096 × 4096 بكسل.",
+  "The image changed. Review it before trying again.": "تغيرت الصورة. راجعها قبل المحاولة مرة أخرى.",
+  "The image could not be saved. Try again.": "تعذر حفظ الصورة. حاول مرة أخرى.",
   "Profile image": "الصورة الشخصية",
   "Organization logo": "شعار المؤسسة",
@@ -21,98 +21,4 @@
   "Material image": "صورة المادة",
   "Product image": "صورة المنتج",
-  "Notifications ({count} unread)": "الإشعارات ({count} غير مقروءة)",
-  "Current Project": "المشروع الحالي",
-  "Material Listings": "قوائم المواد",
-  "Close inspector": "إغلاق لوحة التفاصيل",
-  "Reload": "إعادة التحميل",
-  "Reloading replaces your unsaved RFQ changes with the saved draft.": "ستحل المسودة المحفوظة محل تعديلاتك غير المحفوظة عند إعادة التحميل.",
-  "Sourcing": "التوريد",
-  "Fulfillment": "التنفيذ",
-  "Enter your password": "أدخل كلمة المرور",
-  "Collapse": "طيّ",
-  "Manager Workspace": "مساحة عمل المدير",
-  "Procurement Officer Workspace": "مساحة عمل مسؤول المشتريات",
-  "Site Engineer Workspace": "مساحة عمل مهندس الموقع",
-  "Supplier Workspace": "مساحة عمل المورّد",
-  "Executive Dashboard": "لوحة القيادة التنفيذية",
-  "Command Center": "مركز القيادة",
-  "Site-First Workspace": "مساحة عمل المواقع",
-  "Procurement Matrix": "مصفوفة المشتريات",
-  "Dashboard layout": "تخطيط لوحة المعلومات",
-  "Good morning, {name}": "صباح الخير، {name}",
-  "Good afternoon, {name}": "مساء الخير، {name}",
-  "Good evening, {name}": "مساء الخير، {name}",
-  "{count} active project is underway": "يجري تنفيذ {count} مشروع نشط",
-  "{count} active projects are underway": "يجري تنفيذ {count} مشاريع نشطة",
-  "with {count} Material Request awaiting your approval decision.": "مع {count} طلب مواد بانتظار قرار اعتمادك.",
-  "with {count} Material Requests awaiting your approval decision.": "مع {count} طلبات مواد بانتظار قرار اعتمادك.",
-  "Manager Workspace · Operational Overview": "مساحة عمل المدير · نظرة تشغيلية",
-  "{workspace} · Operational Overview": "{workspace} · نظرة تشغيلية",
-  "Procurement stages": "مراحل المشتريات",
-  "Active Projects": "المشاريع النشطة",
-  "{active} Active · {completed} Completed": "{active} نشطة · {completed} مكتملة",
-  "Loading Projects…": "جارٍ تحميل المشاريع…",
-  "Projects could not be loaded. Open Projects to try again.": "تعذّر تحميل المشاريع. افتح المشاريع للمحاولة مرة أخرى.",
-  "No active Projects yet.": "لا توجد مشاريع نشطة بعد.",
-  "Requires Your Attention": "يتطلب انتباهك",
-  "Material Requests awaiting eligible Manager decisions.": "طلبات مواد بانتظار قرارات المدير المؤهل.",
-  "{count} Pending": "{count} قيد الانتظار",
-  "Task Operations": "عمليات المهام",
-  "Distribution across authorized project task states.": "التوزيع على حالات مهام المشاريع المصرّح بها.",
-  "{count} Overdue Tasks": "{count} مهام متأخرة",
-  "Procurement Overview": "نظرة عامة على المشتريات",
-  "Aggregate Counts": "أعداد إجمالية",
-  "Awaiting POs": "أوامر بانتظار التنفيذ",
-  "Delivery Operations": "عمليات التسليم",
-  "Deliveries Workspace": "مساحة عمل التسليمات",
-  "Shipment Indicators": "مؤشرات الشحنات",
-  "Delivery Indicators": "مؤشرات التسليم",
-  "Executive Command · {name}": "القيادة التنفيذية · {name}",
-  "Operational Command": "القيادة التشغيلية",
-  "{projects} active projects, {rfqs} open RFQs, and {pending} Material Requests queued for Manager decision.": "{projects} مشاريع نشطة، و{rfqs} طلبات عروض أسعار مفتوحة، و{pending} طلبات مواد بانتظار قرار المدير.",
-  "Review {count} Approvals": "مراجعة {count} اعتمادات",
-  "Open Projects": "فتح المشاريع",
-  "{count} Completed": "{count} مكتملة",
-  "Action Needed": "يتطلب إجراء",
-  "{count} Approved Req.": "{count} طلبات معتمدة",
-  "Approval Attention Queue": "قائمة الاعتمادات المنتظرة",
-  "Task-State Distribution": "توزيع حالات المهام",
-  "{count} Overdue": "{count} متأخرة",
-  "Featured Active Site": "موقع نشط مميز",
-  "Open Workspace": "فتح مساحة العمل",
-  "{name} · Manager Workspace": "{name} · مساحة عمل المدير",
-  "Active Construction Projects": "مشاريع البناء النشطة",
-  "View Full Portfolio": "عرض المحفظة كاملة",
-  "Authorized projects": "المشاريع المصرّح بها",
-  "Pending Material Request Decisions": "قرارات طلبات المواد المعلّقة",
-  "Operational counts": "الأعداد التشغيلية",
-  "{name} · Procurement Operations": "{name} · عمليات المشتريات",
-  "Ordered by Submission Deadline": "مرتبة حسب الموعد النهائي للتقديم",
-  "Procurement metrics": "مؤشرات المشتريات",
-  "Open RFQs by Deadline": "طلبات عروض الأسعار المفتوحة حسب الموعد النهائي",
-  "Top {shown} of {total}": "أول {shown} من {total}",
-  "Deadline": "الموعد النهائي",
-  "No open RFQs with a future deadline.": "لا توجد طلبات عروض أسعار مفتوحة بموعد نهائي قادم.",
-  "Open": "فتح",
-  "Selected RFQ": "طلب عرض الأسعار المحدد",
-  "Currency": "العملة",
-  "Submission Deadline": "الموعد النهائي للتقديم",
-  "RFQ details could not be loaded. Open the RFQ workspace to try again.": "تعذّر تحميل تفاصيل طلب عرض الأسعار. افتح مساحة العمل للمحاولة مرة أخرى.",
-  "Open the full RFQ workspace to inspect material lines, source Material Request Item allocations, and invited supplier quotations.": "افتح مساحة عمل طلب عرض الأسعار الكاملة لفحص بنود المواد وتخصيصات بنود طلبات المواد المصدر وعروض الموردين المدعوّين.",
-  "Open RFQ Workspace": "فتح مساحة عمل طلب عرض الأسعار",
-  "Compare Quotations": "مقارنة عروض الأسعار",
-  "No Material Requests are waiting for your decision.": "لا توجد طلبات مواد بانتظار قرارك.",
-  "Review {title}": "مراجعة {title}",
-  "Review": "مراجعة",
-  "Review Request": "مراجعة الطلب",
-  "Close": "إغلاق",
-  "Overview": "نظرة عامة",
-  "Loading…": "جارٍ التحميل…",
-  "Requested by {name}": "طلبه {name}",
-  "No RFQs yet.": "لا توجد طلبات عروض أسعار بعد.",
-  "Open RFQ": "فتح طلب عرض الأسعار",
-  "No Tasks yet.": "لا توجد مهام بعد.",
-  "Project Team": "فريق المشروع",
-  "Illustrative Cover": "غلاف توضيحي",
   " (required)": " (مطلوب)",
   " (you)": " (أنت)",
@@ -186,5 +92,4 @@
   "BuildPro could not be reached. Check your connection and try again.": "تعذّر الوصول إلى BuildPro. تحقّق من اتصالك وحاول مرة أخرى.",
   "BuildPro Workspace": "مساحة عمل BuildPro",
-  "Breadcrumb": "مسار التنقل",
   "Buyer role": "دور المشتري",
   "Cancel": "إلغاء",
@@ -389,5 +294,4 @@
   "Find a Site Engineer": "البحث عن مهندس موقع",
   "Find suppliers": "البحث عن موردين",
-  "Gallery": "معرض",
   "Finish the remaining Tasks before completing this Project.": "أنهِ المهام المتبقية قبل إكمال هذا المشروع.",
   "Greater than 0; up to 3 decimal places.": "أكبر من 0، وبثلاث منازل عشرية كحد أقصى.",
@@ -429,5 +333,4 @@
   "Linked Task saved.": "تم حفظ المهمة المرتبطة.",
   "Listing availability": "توفر القائمة",
-  "List": "قائمة",
   "Listing changes require an active supplier profile.": "تتطلب تغييرات القوائم ملف مورد نشطًا.",
   "Listing saved.": "تم حفظ القائمة.",
@@ -615,10 +518,8 @@
   "Project coordination": "تنسيق المشاريع",
   "Project details": "تفاصيل المشروع",
-  "Project gallery": "معرض المشاريع",
   "Project members": "أعضاء المشروع",
   "Project name": "اسم المشروع",
   "Project name saved.": "تم حفظ اسم المشروع.",
   "Project unavailable": "المشروع غير متاح",
-  "Project view": "طريقة عرض المشاريع",
   "Project workspace areas": "أقسام مساحة عمل المشروع",
   "Project-scoped sourcing and supplier invitations.": "توفير المصادر ودعوات الموردين ضمن نطاق المشروع.",
@@ -676,4 +577,10 @@
   "Reload comparison": "إعادة تحميل المقارنة",
   "Reload latest RFQ": "إعادة تحميل أحدث طلب عرض أسعار",
+  "Theme": "المظهر",
+  "Light": "فاتح",
+  "Dark": "داكن",
+  "System": "النظام",
+  "Reload": "إعادة التحميل",
+  "Reloading replaces your unsaved RFQ changes with the saved draft.": "ستحل المسودة المحفوظة محل تعديلاتك غير المحفوظة عند إعادة التحميل.",
   "Reload latest data": "إعادة تحميل أحدث البيانات",
   "Reload latest details": "إعادة تحميل أحدث التفاصيل",
@@ -936,8 +843,4 @@
   "This Project address is invalid.": "عنوان هذا المشروع غير صالح.",
   "This Project has no RFQs.": "لا توجد طلبات عروض أسعار لهذا المشروع.",
-  "Project status": "حالة المشروع",
-  "Reload Project status": "إعادة تحميل حالة المشروع",
-  "Project status could not be checked. Reload and try again.": "تعذر التحقق من حالة المشروع. أعد التحميل وحاول مرة أخرى.",
-  "This Project is completed. Material Requests are read-only.": "اكتمل هذا المشروع. طلبات المواد للقراءة فقط.",
   "This Project is completed. Its business details are read-only.": "اكتمل هذا المشروع. تفاصيل أعماله للقراءة فقط.",
   "This Project or member is unavailable or outside your access.": "هذا المشروع أو العضو غير متاح أو خارج نطاق وصولك.",
@@ -1107,8 +1010,4 @@
   "← Back to quotations": "→ العودة إلى عروض الأسعار",
   "Language": "اللغة",
-  "Theme": "المظهر",
-  "Light": "فاتح",
-  "Dark": "داكن",
-  "System": "النظام",
   "SKU": "رمز الصنف",
   "{poNumber} fulfillment": "تنفيذ {poNumber}",
@@ -1138,4 +1037,153 @@
   "Building materials stocked on pallet racking in a warehouse": "مواد بناء مخزّنة على رفوف المنصات في مستودع",
   "Concrete mixer truck arriving at a construction site": "شاحنة خلط خرسانة تصل إلى موقع بناء",
+  // Architectural UI (login, shell, dashboards, Projects Portfolio and Project Details workspace).
+  "Construction procurement": "مشتريات البناء",
+  "Project & Material Operations": "عمليات المشاريع والمواد",
+  "Build smarter. Deliver better.": "ابنِ بذكاء. سلّم بشكل أفضل.",
+  "One connected workspace for construction procurement. Coordinate material requests, approvals, supplier quotations, purchase orders, and site receiving in one place.": "مساحة عمل واحدة متصلة لمشتريات البناء. نسّق طلبات المواد والاعتمادات وعروض أسعار الموردين وأوامر الشراء والاستلام في الموقع من مكان واحد.",
+  "Connected Procurement Lifecycle": "دورة مشتريات متصلة",
+  "Built for Project Teams & Suppliers": "مصمّمة لفرق المشاريع والموردين",
+  "LTR · RTL Ready": "يدعم الاتجاهين LTR · RTL",
+  "Requisition": "الطلب",
+  "Material requests & approvals": "طلبات المواد والاعتمادات",
+  "Sourcing": "التوريد",
+  "RFQs & supplier quotations": "طلبات عروض الأسعار وعروض الموردين",
+  "Fulfillment": "التنفيذ",
+  "Purchase orders & receiving": "أوامر الشراء والاستلام",
+  "Sign in to your workspace": "سجّل الدخول إلى مساحة عملك",
+  "Use your BuildPro account credentials to access your assigned projects and procurement queues.": "استخدم بيانات اعتماد حسابك في BuildPro للوصول إلى مشاريعك المسندة وقوائم المشتريات.",
+  "name@company.com": "name@company.com",
+  "Enter your password": "أدخل كلمة المرور",
+  "Need workspace access or role permissions? Contact your organization administrator.": "هل تحتاج إلى الوصول إلى مساحة العمل أو صلاحيات دور؟ تواصل مع مسؤول مؤسستك.",
+  "Collapse": "طيّ",
+  "Breadcrumb": "مسار التنقل",
+  "Notifications ({count} unread)": "الإشعارات ({count} غير مقروءة)",
+  "Manager Workspace": "مساحة عمل المدير",
+  "Procurement Officer Workspace": "مساحة عمل مسؤول المشتريات",
+  "Site Engineer Workspace": "مساحة عمل مهندس الموقع",
+  "Supplier Workspace": "مساحة عمل المورّد",
+  "Administration Workspace": "مساحة عمل الإدارة",
+  "Executive Dashboard": "لوحة القيادة التنفيذية",
+  "Command Center": "مركز القيادة",
+  "Site-First Workspace": "مساحة عمل المواقع",
+  "Procurement Matrix": "مصفوفة المشتريات",
+  "Dashboard layout": "تخطيط لوحة المعلومات",
+  "Good morning, {name}": "صباح الخير، {name}",
+  "Good afternoon, {name}": "مساء الخير، {name}",
+  "Good evening, {name}": "مساء الخير، {name}",
+  "{count} active project is underway": "يجري تنفيذ {count} مشروع نشط",
+  "{count} active projects are underway": "يجري تنفيذ {count} مشاريع نشطة",
+  "with {count} Material Request awaiting your approval decision.": "مع {count} طلب مواد بانتظار قرار اعتمادك.",
+  "with {count} Material Requests awaiting your approval decision.": "مع {count} طلبات مواد بانتظار قرار اعتمادك.",
+  "Manager Workspace · Operational Overview": "مساحة عمل المدير · نظرة تشغيلية",
+  "{workspace} · Operational Overview": "{workspace} · نظرة تشغيلية",
+  "Procurement stages": "مراحل المشتريات",
+  "Active Projects": "المشاريع النشطة",
+  "{active} Active · {completed} Completed": "{active} نشطة · {completed} مكتملة",
+  "Loading Projects…": "جارٍ تحميل المشاريع…",
+  "Projects could not be loaded. Open Projects to try again.": "تعذّر تحميل المشاريع. افتح المشاريع للمحاولة مرة أخرى.",
+  "No active Projects yet.": "لا توجد مشاريع نشطة بعد.",
+  "Requires Your Attention": "يتطلب انتباهك",
+  "Material Requests awaiting eligible Manager decisions.": "طلبات مواد بانتظار قرارات المدير المؤهل.",
+  "{count} Pending": "{count} قيد الانتظار",
+  "Task Operations": "عمليات المهام",
+  "Distribution across authorized project task states.": "التوزيع على حالات مهام المشاريع المصرّح بها.",
+  "{count} Overdue Tasks": "{count} مهام متأخرة",
+  "Procurement Overview": "نظرة عامة على المشتريات",
+  "Aggregate Counts": "أعداد إجمالية",
+  "Awaiting POs": "أوامر بانتظار التنفيذ",
+  "Delivery Operations": "عمليات التسليم",
+  "Deliveries Workspace": "مساحة عمل التسليمات",
+  "Shipment Indicators": "مؤشرات الشحنات",
+  "Delivery Indicators": "مؤشرات التسليم",
+  "Executive Command · {name}": "القيادة التنفيذية · {name}",
+  "Operational Command": "القيادة التشغيلية",
+  "{projects} active projects, {rfqs} open RFQs, and {pending} Material Requests queued for Manager decision.": "{projects} مشاريع نشطة، و{rfqs} طلبات عروض أسعار مفتوحة، و{pending} طلبات مواد بانتظار قرار المدير.",
+  "Review {count} Approvals": "مراجعة {count} اعتمادات",
+  "Open Projects": "فتح المشاريع",
+  "{count} Completed": "{count} مكتملة",
+  "Action Needed": "يتطلب إجراء",
+  "{count} Approved Req.": "{count} طلبات معتمدة",
+  "Approval Attention Queue": "قائمة الاعتمادات المنتظرة",
+  "Task-State Distribution": "توزيع حالات المهام",
+  "{count} Overdue": "{count} متأخرة",
+  "Featured Active Site": "موقع نشط مميز",
+  "Open Workspace": "فتح مساحة العمل",
+  "{name} · Manager Workspace": "{name} · مساحة عمل المدير",
+  "Active Construction Projects": "مشاريع البناء النشطة",
+  "View Full Portfolio": "عرض المحفظة كاملة",
+  "Authorized projects": "المشاريع المصرّح بها",
+  "Pending Material Request Decisions": "قرارات طلبات المواد المعلّقة",
+  "Operational counts": "الأعداد التشغيلية",
+  "{name} · Procurement Operations": "{name} · عمليات المشتريات",
+  "Ordered by Submission Deadline": "مرتبة حسب الموعد النهائي للتقديم",
+  "Procurement metrics": "مؤشرات المشتريات",
+  "Open RFQs by Deadline": "طلبات عروض الأسعار المفتوحة حسب الموعد النهائي",
+  "Top {shown} of {total}": "أول {shown} من {total}",
+  "Deadline": "الموعد النهائي",
+  "No open RFQs with a future deadline.": "لا توجد طلبات عروض أسعار مفتوحة بموعد نهائي قادم.",
+  "Open": "فتح",
+  "Selected RFQ": "طلب عرض الأسعار المحدد",
+  "Currency": "العملة",
+  "Submission Deadline": "الموعد النهائي للتقديم",
+  "RFQ details could not be loaded. Open the RFQ workspace to try again.": "تعذّر تحميل تفاصيل طلب عرض الأسعار. افتح مساحة العمل للمحاولة مرة أخرى.",
+  "Open the full RFQ workspace to inspect material lines, source Material Request Item allocations, and invited supplier quotations.": "افتح مساحة عمل طلب عرض الأسعار الكاملة لفحص بنود المواد وتخصيصات بنود طلبات المواد المصدر وعروض الموردين المدعوّين.",
+  "Open RFQ Workspace": "فتح مساحة عمل طلب عرض الأسعار",
+  "Compare Quotations": "مقارنة عروض الأسعار",
+  "No Material Requests are waiting for your decision.": "لا توجد طلبات مواد بانتظار قرارك.",
+  "Review {title}": "مراجعة {title}",
+  "Review": "مراجعة",
+  "Review Request": "مراجعة الطلب",
+  "Search project name...": "ابحث باسم المشروع...",
+  "Create New Project": "إنشاء مشروع جديد",
+  "Only the project name is required to initialize an active workspace. Your organization and creator membership are assigned by BuildPro.": "يلزم اسم المشروع فقط لإنشاء مساحة عمل نشطة. يحدّد BuildPro مؤسستك وعضويتك كمنشئ.",
+  "Close": "إغلاق",
+  "Project Messages": "رسائل المشروع",
+  "Project Tasks": "مهام المشروع",
+  "Overview": "نظرة عامة",
+  "Tasks ({count})": "المهام ({count})",
+  "Material Requests ({count})": "طلبات المواد ({count})",
+  "RFQs ({count})": "طلبات عروض الأسعار ({count})",
+  "Team ({count})": "الفريق ({count})",
+  "Loading…": "جارٍ التحميل…",
+  "Latest requests in this Project": "أحدث الطلبات في هذا المشروع",
+  "Manage Requests": "إدارة الطلبات",
+  "No Material Requests yet.": "لا توجد طلبات مواد بعد.",
+  "Material Requests are unavailable here. Open Manage Requests to try again.": "طلبات المواد غير متاحة هنا. افتح إدارة الطلبات للمحاولة مرة أخرى.",
+  "Requested by {name}": "طلبه {name}",
+  "Open Material Request from {name}": "فتح طلب المواد المقدّم من {name}",
+  "View Detail": "عرض التفاصيل",
+  "Active and draft requests for quotation": "طلبات عروض الأسعار النشطة والمسودات",
+  "Manage RFQs": "إدارة طلبات عروض الأسعار",
+  "No RFQs yet.": "لا توجد طلبات عروض أسعار بعد.",
+  "RFQs are unavailable here. Open Manage RFQs to try again.": "طلبات عروض الأسعار غير متاحة هنا. افتح إدارة طلبات عروض الأسعار للمحاولة مرة أخرى.",
+  "Open RFQ {title}": "فتح طلب عرض الأسعار {title}",
+  "Open RFQ": "فتح طلب عرض الأسعار",
+  "Recent Tasks": "أحدث المهام",
+  "All Tasks": "كل المهام",
+  "No Tasks yet.": "لا توجد مهام بعد.",
+  "Tasks are unavailable here. Open All Tasks to try again.": "المهام غير متاحة هنا. افتح كل المهام للمحاولة مرة أخرى.",
+  "Assigned: {name}": "المسند إليه: {name}",
+  "Project Team": "فريق المشروع",
+  "Project team": "فريق المشروع",
+  "Manage Members": "إدارة الأعضاء",
+  "No members yet.": "لا يوجد أعضاء بعد.",
+  "Members are unavailable here. Use Manage Members to try again.": "الأعضاء غير متاحين هنا. استخدم إدارة الأعضاء للمحاولة مرة أخرى.",
+  "Projects Portfolio": "محفظة المشاريع",
+  "Authorized Portfolio": "المحفظة المصرّح بها",
+  "View mode": "طريقة العرض",
+  "Gallery": "معرض",
+  "List": "قائمة",
+  "Showing {from}–{to} of {total} projects": "عرض {from}–{to} من {total} مشاريع",
+  "Showing 0 projects": "لا توجد مشاريع معروضة",
+  "Illustrative Cover": "غلاف توضيحي",
+  "Authorized Manager Workspace": "مساحة عمل المدير المصرّح بها",
+  "Shared with you": "مشارك معك",
+  "Project Name": "اسم المشروع",
+  "Commercial tower under construction at golden hour": "برج تجاري قيد الإنشاء وقت الغروب",
+  "Glass office tower rising behind tower cranes in a city centre": "برج مكاتب زجاجي يرتفع خلف رافعات برجية في وسط المدينة",
+  "Arched transit station roof under construction above rail platforms": "سقف مقوّس لمحطة نقل قيد الإنشاء فوق أرصفة القطارات",
+  "Aerial view of a logistics campus with solar roofs and loading docks": "منظر جوي لمجمّع لوجستي بأسطح شمسية وأرصفة تحميل",
+  "Cable-stayed bridge over calm water at sunset": "جسر معلّق بالكابلات فوق مياه هادئة عند الغروب",
 }

@@ -1151,5 +1199,10 @@
 ]

-for (const entries of [managerArabic, siteArabic, procurementArabic, adminArabic]) {
-  for (const [key, value] of Object.entries(entries)) if (!Object.hasOwn(arabic, key)) arabic[key] = value
-}
+// Manager Architectural & Signature workspace text; existing entries keep precedence.
+for (const [key, value] of Object.entries(managerArabic)) if (!Object.hasOwn(arabic, key)) arabic[key] = value
+for (const [key, value] of Object.entries(siteArabic)) if (!Object.hasOwn(arabic, key)) arabic[key] = value
+for (const [key, value] of Object.entries(adminArabic)) if (!Object.hasOwn(arabic, key)) arabic[key] = value
+for (const [key, value] of Object.entries(procurementArabic)) if (!Object.hasOwn(arabic, key)) arabic[key] = value
+
+/** Adds translations for a separately loaded bundle (the dev-only Admin preview shell); existing entries keep precedence. */
+export function extendArabic(entries) { for (const [key, value] of Object.entries(entries)) if (!Object.hasOwn(arabic, key)) arabic[key] = value }
````

## web/src/layouts/AppLayout.jsx

````diff
---
+++
@@ -1,26 +1,26 @@
 import { RecordImage } from '../components/RecordImage.jsx'
+import { RecordImageContext } from '../components/RecordImageContext.js'
+import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
+import { adminRoute, followLink, supplierPath, buyerRfqPath, supplierRfqPath, purchaseOrderRoute, deliveryRoute, messagingRoute, quotationRoute, buyerQuotationPath, supplierQuotationPath, projectArea } from '../app/navigation.js'
 import { projectContext } from '../app/projectContext.js'
-import { isManagerOversight, notificationsChanged } from '../features/manager-workspace/managerPresentation.js'
 import { isEngineerExperience } from '../features/site-engineer-workspace/siteModel.js'
-import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
-import { adminNavigation, adminRoute, projectArea as parseProjectArea, followLink, supplierPath, buyerRfqPath, supplierRfqPath, purchaseOrderRoute, deliveryRoute, messagingRoute, quotationRoute, buyerQuotationPath, supplierQuotationPath } from '../app/navigation.js'
-import { BrandMark, Icon } from '../components/Icon.jsx'
+import { notificationsChanged } from '../features/manager-workspace/managerPresentation.js'
+import { Symbol } from '../components/Symbol.jsx'
+import { RailMark } from '../components/BrandTile.jsx'
+import { LanguageSwitcher } from '../i18n/LanguageSwitcher.jsx'
 import { ThemeSelector } from '../components/ThemeSelector.jsx'
-import { LanguageSwitcher } from '../i18n/LanguageSwitcher.jsx'
-import { isSupplierExperience } from '../features/procurement-workspace/procurementModel.js'
-import { supplierListingsPath } from '../features/procurement-workspace/experienceRoutes.js'
 import { supplierManage, supplierRoot } from '../features/supplier-catalog/supplierValidation.js'
 import { dashboardRoles } from '../features/dashboard/dashboardApi.js'
-import { canReadProjects } from '../features/project-management/projectValidation.js'
+import { canManageProjects, canReadProjects } from '../features/project-management/projectValidation.js'
 import { canReadMessages } from '../features/messaging/messagingApi.js'
+import { createNotificationApi } from '../features/notifications/notificationApi.js'
 import { canViewBuyerDeliveries } from '../features/delivery-receiving/deliveryApi.js'
 import { canViewBuyerRfqs, canViewSupplierRfqs } from '../features/rfq-management/rfqApi.js'
+import { PageChromeContext } from './pageChromeContext.js'
 import { t } from '../i18n/i18n.js'
-import { createNotificationApi } from '../features/notifications/notificationApi.js'
-import { WorkspaceChromeContext } from './workspaceChromeContext.js'

 const compactNavigation = '(max-width: 820px)'

-export function AppLayout({ children, user, onLogout, path = '/', canBrowseCatalog = false, supplierAccess, onNavigate, request, admin = false }) {
+export function AppLayout({ children, user, onLogout, path = '/', canBrowseCatalog = false, supplierAccess, supplierExperience = false, onNavigate, request, admin = false }) {
   const [drawerPath, setDrawerPath] = useState(null)
   const ordersPath = canViewSupplierRfqs(user) ? '/supplier/purchase-orders' : canViewBuyerRfqs(user) ? '/purchase-orders' : null
@@ -29,11 +29,16 @@
   const deliveryArea = Boolean(deliveryRoute(path))
   const ordersArea = !deliveryArea && ordersPath && (path === ordersPath || path.startsWith(ordersPath + '/'))
-  const projectArea = path.startsWith('/projects') || path.startsWith('/tasks/') || path.startsWith('/material-requests/') || buyerRfqPath(path) || buyerQuotationPath(path) || Boolean(purchaseOrderRoute(path)?.rfqId)
+  const area = projectArea(path)
+  // Managers get the current Project's areas in the rail; the Project is taken from the path or the last one opened.
+  const siteEngineer = isEngineerExperience(user)
+  const contextProject = canManageProjects(user) || siteEngineer ? projectContext(path) : null
+  const projectsActive = (path.startsWith('/projects') && !(contextProject && area)) || path.startsWith('/tasks/') || path.startsWith('/material-requests/') || buyerRfqPath(path) || buyerQuotationPath(path) || Boolean(purchaseOrderRoute(path)?.rfqId)

   const [compact, setCompact] = useState(() => window.matchMedia(compactNavigation).matches)
+  // The designs open on the 72px icon rail; the footer toggle expands it to the 240px labelled sidebar.
   const [collapsed, setCollapsed] = useState(true)
-  const [pageTitle, setPageTitle] = useState(null)
-  const [actionTarget, setActionTarget] = useState(null)
-  const chrome = useMemo(() => ({ path, setPageTitle, actionTarget }), [path, actionTarget])
+  const [trail, setTrail] = useState(null)
+  const [actions, setActions] = useState(null)
+  const unread = useUnreadCount(request, path)
   const sidebar = useRef(null)
   const menu = useRef(null)
@@ -45,4 +50,5 @@
   const drawerOpen = compact && drawerPath === path
   const closeDrawer = () => setDrawerPath(null)
+  const chrome = useMemo(() => ({ setTrail, actions }), [actions])

   useEffect(() => {
@@ -118,49 +124,51 @@
   const link = (key, label, icon, href, active) => ({ key, label, icon, href, active })
   const action = (key, label, icon, onClick, active) => ({ key, label, icon, onClick, active })
-  const manager = isManagerOversight(user)
-  const unread = useUnreadCount(manager ? request : null, path)
-  const engineer = isEngineerExperience(user)
-  const contextProject = manager || engineer ? projectContext(path, user.id) : null
-  const activeProjectArea = parseProjectArea(path)
-  const projectLink = (area, label, icon) => link(
-    'project-' + area, label, icon, '/projects/' + contextProject + '/' + area, activeProjectArea?.area === area,
-  )
-  const adminSection = adminRoute(path)?.section
-  const groups = (admin ? [['Administration', [
-    ...adminNavigation.map(({ key, label, icon, href }) => link(key, label, icon, href, key === adminSection)),
-    link('account', 'Account', 'account', '/account', path === '/account'),
-  ]]] : [
+  const adminArea = adminRoute(path)
+  // Platform administrator sessions see only Admin destinations and their own notifications (server-enforced as well).
+  const groups = admin ? [
+    ['Administration', [
+      link('admin-dashboard', 'Admin Dashboard', 'dashboard', '/admin', adminArea?.section === 'dashboard'),
+      link('admin-users', 'Users', 'group', '/admin/users', adminArea?.section === 'users'),
+      link('admin-organizations', 'Organizations', 'apartment', '/admin/organizations', adminArea?.section === 'organizations'),
+      link('admin-roles', 'Roles & Permissions', 'visibility', '/admin/roles', adminArea?.section === 'roles'),
+      link('admin-monitoring', 'Monitoring', 'schedule', '/admin/monitoring', adminArea?.section === 'monitoring'),
+      link('admin-settings', 'Settings', 'layers', '/admin/settings', adminArea?.section === 'settings'),
+    ]],
+    ['Communication', [link('notifications', 'Notifications', 'notifications', '/notifications', path === '/notifications')]],
+  ] : [
     ['Workspace', [
-      action('account', 'Account', 'account', () => { onNavigate('account'); closeDrawer() }, path === '/'),
+      action('account', 'Account', 'person', () => { onNavigate('account'); closeDrawer() }, path === '/'),
       dashboardRoles(user).length > 0 && link('dashboard', 'Dashboard', 'dashboard', '/dashboard', path === '/dashboard'),
       // Material Requests are Project-scoped (contract §7), so they are reached through Projects.
-      canReadProjects(user) && link('projects', 'Projects', 'projects', '/projects', projectArea && !(contextProject && activeProjectArea)),
+      canReadProjects(user) && link('projects', 'Projects', 'apartment', '/projects', projectsActive),
     ]],
     ['Current Project', contextProject ? [
-      manager && projectLink('team', 'Team', 'users'),
-      projectLink('tasks', 'Tasks', 'clipboardCheck'),
-      projectLink('material-requests', 'Material Requests', 'catalog'),
-      manager && projectLink('approvals', 'Approval Center', 'checkCircle'),
-      canViewBuyerRfqs(user) && projectLink('rfqs', 'RFQs', 'rfq'),
+      !siteEngineer && link('project-team', 'Team', 'group', `/projects/${contextProject}/team`, area?.area === 'team'),
+      link('project-tasks', 'Tasks', 'assignment', `/projects/${contextProject}/tasks`, area?.area === 'tasks'),
+      link('project-requests', 'Material Requests', 'inventory2', `/projects/${contextProject}/material-requests`, area?.area === 'material-requests'),
+      !siteEngineer && link('project-approvals', 'Approval Center', 'taskAlt', `/projects/${contextProject}/approvals`, area?.area === 'approvals'),
+      canViewBuyerRfqs(user) && link('project-rfqs', 'RFQs', 'requestQuote', `/projects/${contextProject}/rfqs`, area?.area === 'rfqs'),
     ] : []],
     ['Procurement', [
-      canBrowseCatalog && action('catalog', 'Material Catalog', 'catalog', () => { onNavigate('catalog'); closeDrawer() }, path === '/catalog'),
-      supplierAccess?.manage && link('supplier-catalog', 'Supplier Catalog', 'store', supplierManage, path === supplierManage),
-      supplierAccess?.manage && isSupplierExperience(user) && link('supplier-listings', 'Material Listings', 'catalog', supplierListingsPath, path === supplierListingsPath),
-      supplierAccess?.discover && link('find-suppliers', 'Find Suppliers', 'search', supplierRoot, supplierPath(path) && path !== supplierManage && path !== supplierListingsPath),
-      supplierAccess?.manage && link('rfq-invitations', 'RFQ Invitations', 'rfq', '/supplier/rfqs', supplierRfqPath(path) || supplierQuotationPath(path)),
-      ordersPath && link('orders', 'Purchase Orders', 'orders', ordersPath, Boolean(ordersArea)),
-      deliveryPath && link('deliveries', 'Deliveries', 'delivery', deliveryPath, deliveryArea),
+      canBrowseCatalog && action('catalog', 'Material Catalog', 'inventory2', () => { onNavigate('catalog'); closeDrawer() }, path === '/catalog'),
+      supplierAccess?.manage && link('supplier-catalog', 'Supplier Catalog', 'storefront', supplierManage, path === supplierManage),
+      supplierAccess?.manage && supplierExperience && link('supplier-listings', 'Material Listings', 'inventory2', `${supplierRoot}/listings`, path === `${supplierRoot}/listings`),
+      supplierAccess?.discover && link('find-suppliers', 'Find Suppliers', 'travelExplore', supplierRoot, supplierPath(path) && path !== supplierManage),
+      supplierAccess?.manage && link('rfq-invitations', 'RFQ Invitations', 'requestQuote', '/supplier/rfqs', supplierRfqPath(path) || supplierQuotationPath(path)),
+      ordersPath && link('orders', 'Purchase Orders', 'receiptLong', ordersPath, Boolean(ordersArea)),
+      deliveryPath && link('deliveries', 'Deliveries', 'localShipping', deliveryPath, deliveryArea),
     ]],
     ['Communication', [
-      link('notifications', 'Notifications', 'bell', '/notifications', path === '/notifications'),
-      canReadMessages(user) && link('messages', 'Messages', 'mail', '/messages', messagesArea),
+      link('notifications', 'Notifications', 'notifications', '/notifications', path === '/notifications'),
+      canReadMessages(user) && link('messages', 'Messages', 'forum', '/messages', messagesArea),
     ]],
-  ]).map(([label, items]) => [label, items.filter(Boolean)]).filter(([, items]) => items.length > 0)
+  ].map(([label, items]) => [label, items.filter(Boolean)]).filter(([, items]) => items.length > 0)
   const rail = collapsed && !compact
-  const projectsParent = path.startsWith('/projects/') && canReadProjects(user)
-  const currentPage = pageTitle?.path === path ? pageTitle.title : t(admin && adminSection ? adminNavigation.find(item => item.key === adminSection).label : pageContext(path, supplierManage))
+  const role = primaryRoleCode(user.roles)
+  const crumbs = trail ? trail.flatMap(item => item.workspace ? defaultTrail(path, role, admin).slice(0, -1) : [item]) : defaultTrail(path, role, admin)

   return (
+    <RecordImageContext.Provider value={request}>
+    <PageChromeContext.Provider value={chrome}>
     <div className={`app-shell${rail ? ' app-shell--rail' : ''}`}>
       <div id="primary-sidebar" ref={sidebar} inert={compact && !drawerOpen} onKeyDown={navigationKeys}
@@ -169,13 +177,11 @@
         aria-label={drawerOpen ? t('Workspace navigation') : undefined}>
         <div className="brand">
-          <BrandMark />
+          <RailMark />
           <span className="brand__text">
             <strong>{t("BuildPro")}</strong>
-            <small>{t(admin ? "Administration" : "Procurement workspace")}</small>
+            <small>{t("Procurement workspace")}</small>
           </span>
           {drawerOpen && <button type="button" ref={closeMenu} className="sidebar-close" aria-label={t("Close navigation")}
-            onClick={closeDrawer}><Icon name="close" size={18} /></button>}
-          {!compact && <button type="button" className="sidebar-collapse" aria-label={rail ? t('Expand navigation sidebar') : t('Collapse navigation sidebar')}
-            aria-pressed={rail} onClick={() => setCollapsed(value => !value)}><Icon name={rail ? 'chevronRight' : 'chevronLeft'} size={18} /></button>}
+            onClick={closeDrawer}><Symbol name="close" size={20} /></button>}
         </div>

@@ -186,5 +192,5 @@
               {items.map(item => {
                 const className = `nav-link${item.active ? ' nav-link--active' : ''}`
-                const content = <><Icon name={item.icon} className="nav-link__icon" /><span className="nav-link__label">{t(item.label)}</span></>
+                const content = <><Symbol name={item.icon} filled={item.active} className="nav-link__icon" /><span className="nav-link__label">{t(item.label)}</span></>
                 return <li key={item.key}>{item.href
                   ? <a className={className} aria-current={item.active ? 'page' : undefined} href={item.href} title={t(item.label)} onClick={followNavigationLink}>{content}</a>
@@ -194,4 +200,20 @@
           </div>)}
         </nav>
+
+        <div className="sidebar__footer">
+          {!compact && <button type="button" className="sidebar-collapse" aria-label={rail ? t('Expand navigation sidebar') : t('Collapse navigation sidebar')}
+            aria-pressed={rail} title={rail ? t('Expand navigation sidebar') : t('Collapse navigation sidebar')} onClick={() => setCollapsed(value => !value)}>
+            <Symbol name="dockToRight" size={20} /><span className="sidebar-collapse__label" aria-hidden="true">{t('Collapse')}</span>
+          </button>}
+          <div className="sidebar__identity">
+            <a className="sidebar__avatar" href={admin ? '/account' : '/'} onClick={followLink} aria-label={t('Your account')}>
+              <RecordImage kind="avatars" id={user.id} className="bp-avatar-photo" fallback={initials(user.fullName)} />
+            </a>
+            <span className="sidebar__person">
+              <span className="sidebar__name">{user.fullName}</span>
+              <span className="sidebar__role">{primaryRole(user.roles)}</span>
+            </span>
+          </div>
+        </div>
       </div>

@@ -208,40 +230,35 @@
             onClick={() => setDrawerPath(path)}
           >
-            <Icon name="menu" />
+            <Symbol name="menu" size={22} />
           </button>}
-          <nav className="topbar__breadcrumb" aria-label={t("Breadcrumb")}>
-            <ol className="topbar__trail">
-              <li><span className="topbar__context">{t("BuildPro Workspace")}</span></li>
-              {projectsParent && <li><span className="topbar__divider" aria-hidden="true">/</span>
-                <a href="/projects" onClick={followLink}>{t("Projects")}</a>
-              </li>}
-              <li><span className="topbar__divider" aria-hidden="true">/</span>
-                <span className="topbar__current" aria-current="page" title={currentPage}><bdi>{currentPage}</bdi></span>
-              </li>
+          <nav className="topbar__breadcrumb" aria-label={t('Breadcrumb')}>
+            <ol>
+              <li className="topbar__context">{t("BuildPro")}</li>
+              {crumbs.map((crumb, index) => {
+                const last = index === crumbs.length - 1
+                return <li key={index} className={last ? 'topbar__current' : 'topbar__step'}>
+                  <Symbol name="chevronRight" size={16} className="topbar__divider" />
+                  {crumb.href && !last
+                    ? <a href={crumb.href} onClick={followLink} aria-label={crumb.ariaLabel}><bdi>{crumb.label}</bdi></a>
+                    : <span aria-current={last ? 'page' : undefined}><bdi>{crumb.label}</bdi></span>}
+                </li>
+              })}
             </ol>
           </nav>
-          <div className="topbar__actions" ref={setActionTarget} />
-          <div className="topbar__account">
-            <span className="topbar__avatar" aria-hidden="true"><RecordImage kind="avatars" id={user.id} className="bp-avatar-photo" fallback={initials(user.fullName)} /></span>
-            <span className="topbar__identity">
-              <span className="topbar__user">{user.fullName}</span>
-              <span className="topbar__role">{primaryRole(user.roles)}</span>
-            </span>
-          </div>
-          {manager && <a className="auth-secondary topbar__notifications" href="/notifications" onClick={followLink}
-            aria-label={unread > 0 ? t('Notifications ({count} unread)', { count: unread }) : t('Notifications')}>
-            <Icon name="bell" size={18} />
-            {unread > 0 && <span aria-hidden="true">{unread}</span>}
-          </a>}
-          <div className="appearance-controls">
+          <div className="topbar__tools">
+            <a className="topbar__icon-button" href="/notifications" onClick={followLink}
+              aria-label={unread > 0 ? t('Notifications ({count} unread)', { count: unread }) : t('Notifications')}>
+              <Symbol name="notifications" size={20} />
+              {unread > 0 && <span className="topbar__dot" aria-hidden="true" />}
+            </a>
+            {role && <span className="topbar__role-chip"><span className="topbar__role-dot" aria-hidden="true" />{t(roleNames[role])}</span>}
+            <div className="topbar__actions" ref={setActions} />
             <ThemeSelector />
             <LanguageSwitcher className="topbar__language" />
+            <button className="topbar__signout" type="button" onClick={onLogout}><Symbol name="logout" size={18} /><span>{t("Sign out")}</span></button>
           </div>
-          <button className="auth-secondary topbar__signout" type="button" onClick={onLogout}><Icon name="logout" size={18} /><span>{t("Sign out")}</span></button>
         </header>

-        <main className="main-content" ref={main} tabIndex={-1}>
-          <WorkspaceChromeContext.Provider value={chrome}>{children}</WorkspaceChromeContext.Provider>
-        </main>
+        <main className="main-content" ref={main} tabIndex={-1}>{children}</main>
       </div>

@@ -256,35 +273,7 @@
       )}
     </div>
+    </PageChromeContext.Provider>
+    </RecordImageContext.Provider>
   )
-}
-
-const roleNames = { MANAGER: 'Manager', PROCUREMENT_OFFICER: 'Procurement Officer', SITE_ENGINEER: 'Site Engineer', SUPPLIER: 'Supplier', SYSTEM_ADMINISTRATOR: 'System Administrator' }
-const primaryRole = (roles = []) => roles.length === 0 ? t('Signed in') : roles.length === 1 ? t(roleNames[roles[0]] ?? 'Assigned role') : t('{role} +{count}', { role: t(roleNames[roles[0]] ?? 'Assigned role'), count: roles.length - 1 })
-const initials = name => (name ?? '').trim().split(/\s+/).filter(Boolean).slice(0, 2).map(part => part[0].toUpperCase()).join('') || 'BP'
-
-// Display-only label for the top bar; routing and access stay in App.jsx.
-function pageContext(path, manage) {
-  if (path === '/' || path === '/account') return 'Account'
-  if (path === '/dashboard') return 'Dashboard'
-  if (path === '/catalog') return 'Material catalog'
-  if (path === '/notifications') return 'Notifications'
-  if (path === manage) return 'Supplier catalog'
-  if (supplierPath(path)) return 'Find suppliers'
-  if (supplierRfqPath(path)) return 'RFQ invitations'
-  if (messagingRoute(path)) return 'Messages'
-  if (deliveryRoute(path)) return 'Deliveries'
-  const orders = purchaseOrderRoute(path)
-  if (orders) return orders.rfqId ? 'Quotation comparison' : 'Purchase orders'
-  if (quotationRoute(path)) return 'Quotations'
-  if (buyerRfqPath(path)) return 'RFQs'
-  if (path.startsWith('/tasks/')) return 'Tasks'
-  if (path.startsWith('/material-requests/')) return 'Material requests'
-  if (path === '/projects') return 'Projects'
-  if (/^\/projects\/[^/]+\/tasks$/.test(path)) return 'Tasks'
-  if (/^\/projects\/[^/]+\/material-requests$/.test(path)) return 'Material Requests'
-  if (/^\/projects\/[^/]+\/rfqs$/.test(path)) return 'Project RFQs'
-  if (/^\/projects\/[0-9a-f-]{36}$/i.test(path)) return 'Project details'
-  if (path.startsWith('/projects/')) return 'Project unavailable'
-  return 'Your workspace'
 }

@@ -309,2 +298,40 @@
   return count
 }
+
+const businessRoles = ['MANAGER', 'PROCUREMENT_OFFICER', 'SITE_ENGINEER', 'SUPPLIER']
+const roleNames = { MANAGER: 'Manager', PROCUREMENT_OFFICER: 'Procurement Officer', SITE_ENGINEER: 'Site Engineer', SUPPLIER: 'Supplier', SYSTEM_ADMINISTRATOR: 'System Administrator' }
+const workspaceNames = { MANAGER: 'Manager Workspace', PROCUREMENT_OFFICER: 'Procurement Officer Workspace', SITE_ENGINEER: 'Site Engineer Workspace', SUPPLIER: 'Supplier Workspace', SYSTEM_ADMINISTRATOR: 'Administration Workspace' }
+const primaryRoleCode = (roles = []) => businessRoles.find(role => roles.includes(role)) ?? (roles.includes('SYSTEM_ADMINISTRATOR') ? 'SYSTEM_ADMINISTRATOR' : null)
+const primaryRole = (roles = []) => roles.length === 0 ? t('Signed in') : roles.length === 1 ? t(roleNames[roles[0]] ?? 'Assigned role') : t('{role} +{count}', { role: t(roleNames[roles[0]] ?? 'Assigned role'), count: roles.length - 1 })
+const initials = name => (name ?? '').trim().split(/\s+/).filter(Boolean).slice(0, 2).map(part => part[0].toUpperCase()).join('') || 'BP'
+
+// Display-only breadcrumb; routing and access stay in App.jsx. Pages may replace it with usePageTrail(); a
+// { workspace: true } item stands for the viewer's role workspace segment.
+function defaultTrail(path, role, admin) {
+  const page = t(pageContext(path, supplierManage, admin))
+  return role ? [{ label: t(workspaceNames[role]) }, { label: page }] : [{ label: page }]
+}
+
+const adminPages = { dashboard: 'Admin Dashboard', users: 'User Management', organizations: 'Organization Management', roles: 'Roles & Permissions', monitoring: 'System Monitoring', settings: 'System Settings' }
+// Admin page names appear only in platform administrator sessions; other sessions see the generic fallback.
+function pageContext(path, manage, adminSession) {
+  const admin = adminSession ? adminRoute(path) : null
+  if (admin) return adminPages[admin.section]
+  if (path === '/' || path === '/account') return 'Account'
+  if (path === '/dashboard') return 'Dashboard'
+  if (path === '/catalog') return 'Material catalog'
+  if (path === '/notifications') return 'Notifications'
+  if (path === manage) return 'Supplier catalog'
+  if (supplierPath(path)) return 'Find suppliers'
+  if (supplierRfqPath(path)) return 'RFQ invitations'
+  if (messagingRoute(path)) return 'Messages'
+  if (deliveryRoute(path)) return 'Deliveries'
+  const orders = purchaseOrderRoute(path)
+  if (orders) return orders.rfqId ? 'Quotation comparison' : 'Purchase orders'
+  if (quotationRoute(path)) return 'Quotations'
+  if (buyerRfqPath(path)) return 'RFQs'
+  if (path.startsWith('/tasks/')) return 'Tasks'
+  if (path.startsWith('/material-requests/')) return 'Material requests'
+  if (path.startsWith('/projects')) return 'Projects'
+  return 'Your workspace'
+}
````

## web/src/styles/global.css

````diff
---
+++
@@ -10,4 +10,5 @@
   color: var(--bp-text);
   background: var(--bp-canvas);
+  font-family: var(--bp-font-sans);
   font-size: 14px;
   line-height: 20px;
@@ -19,9 +20,9 @@
 }

-h1 { font-size: 24px; line-height: 32px; letter-spacing: -0.02em; }
-h2 { font-size: 18px; line-height: 26px; letter-spacing: -0.015em; }
-h3 { font-size: 16px; line-height: 24px; letter-spacing: -0.01em; }
-
-a { color: var(--bp-primary); }
+h1 { font-family: var(--bp-font-display); font-size: 28px; line-height: 34px; letter-spacing: -0.4px; }
+h2 { font-family: var(--bp-font-display); font-size: 18px; line-height: 24px; letter-spacing: -0.15px; }
+h3 { font-size: 15px; line-height: 22px; letter-spacing: 0; }
+
+a { color: var(--bp-action); }

 code, kbd, samp, [data-literal] { font-family: var(--bp-font-mono); }
@@ -63,5 +64,10 @@
 }

-.bp-icon { flex: none; }
+.bp-icon, .bp-symbol { flex: none; }
+.bp-symbol--directional:dir(rtl) { transform: scaleX(-1); }
+
+/* Brand tiles (Architectural UI) */
+.bp-rail-mark { display: inline-grid; flex: none; inline-size: 36px; block-size: 36px; place-items: center; border: 1px solid var(--bp-hero-elevated); border-radius: var(--bp-radius-md); background: var(--bp-secondary); }
+.bp-gold-mark { display: inline-grid; flex: none; inline-size: 40px; block-size: 40px; place-items: center; border-radius: var(--bp-radius-md); color: var(--bp-on-accent); background: var(--bp-accent); }

 /* Shell: sidebar --------------------------------------------------------- */
@@ -79,10 +85,12 @@
   width: var(--bp-shell-sidebar);
   flex-direction: column;
+  gap: var(--bp-space-lg);
   overflow-x: hidden;
   overflow-y: auto;
   overscroll-behavior-y: contain;
-  border-inline-end: 1px solid var(--bp-brand-hover);
-  color: var(--bp-on-brand);
-  background: var(--bp-brand-surface);
+  padding: 20px var(--bp-space-sm);
+  border-inline-end: 1px solid var(--bp-secondary);
+  color: var(--bp-on-primary);
+  background: var(--bp-primary);
   transition: width var(--bp-duration-enter) var(--bp-ease-enter);
 }
@@ -96,11 +104,7 @@
   flex: none;
   align-items: center;
-  gap: var(--bp-space-xs);
-  min-height: var(--bp-topbar-height);
-  padding: 6px var(--bp-space-md);
-  border-bottom: 1px solid var(--bp-brand-hover);
-}
-
-.bp-brand-mark { flex: none; }
+  gap: var(--bp-space-sm);
+  padding-inline: 6px;
+}

 .brand__text {
@@ -115,14 +119,18 @@

 .brand strong {
-  color: var(--bp-on-brand);
-  font-size: 16px;
-  line-height: 22px;
-  letter-spacing: -0.01em;
+  color: var(--bp-on-primary);
+  font-family: var(--bp-font-display);
+  font-size: 18px;
+  line-height: 24px;
+  letter-spacing: -0.15px;
 }

 .brand small {
-  color: color-mix(in srgb, var(--bp-on-brand-subtle) 70%, transparent);
-  font-size: 11px;
+  color: color-mix(in srgb, var(--bp-primary-container) 75%, transparent);
+  font-family: var(--bp-font-mono);
+  font-size: 10px;
   line-height: 14px;
+  letter-spacing: 0.04em;
+  text-transform: uppercase;
 }

@@ -133,9 +141,8 @@
   align-items: center;
   justify-content: center;
-  margin-inline-start: auto;
   padding: 0;
   border: 1px solid transparent;
-  border-radius: var(--bp-radius-sm);
-  color: var(--bp-on-brand-subtle);
+  border-radius: var(--bp-radius-md);
+  color: var(--bp-on-brand-muted);
   background: transparent;
   cursor: pointer;
@@ -146,26 +153,41 @@
   inline-size: 46px;
   block-size: 46px;
+  margin-inline-start: auto;
 }

 .sidebar-collapse {
-  inline-size: 28px;
-  block-size: 28px;
+  justify-content: flex-start;
+  gap: var(--bp-space-sm);
+  inline-size: 100%;
+  min-block-size: 40px;
+  padding: var(--bp-space-xs) 10px;
+  font-size: 12px;
+  font-weight: 600;
+  line-height: 16px;
+  letter-spacing: 0.2px;
+  white-space: nowrap;
 }

 .sidebar-close:hover,
 .sidebar-collapse:hover {
-  color: var(--bp-on-brand);
-  background: var(--bp-brand-hover);
+  color: var(--bp-on-primary);
+  background: var(--bp-secondary);
 }

 .sidebar nav {
   display: grid;
-  gap: var(--bp-space-lg);
-  padding: var(--bp-space-md) var(--bp-space-sm);
+  flex: 1 0 auto;
+  align-content: start;
+  gap: var(--bp-space-xs);
 }

 .nav-group {
   display: grid;
-  gap: var(--bp-space-2xs);
+  gap: 6px;
+}
+
+.nav-group + .nav-group {
+  padding-block-start: var(--bp-space-xs);
+  border-block-start: 1px solid color-mix(in srgb, var(--bp-secondary) 70%, transparent);
 }

@@ -174,14 +196,19 @@
   margin: 0;
   color: var(--bp-muted);
+  font-family: var(--bp-font-mono);
   font-size: 11px;
-  font-weight: 600;
-  line-height: 14px;
-  letter-spacing: 0.03em;
+  font-weight: 500;
+  line-height: 16px;
+  letter-spacing: 0.08em;
   text-transform: uppercase;
 }

+/* The designs group destinations without visible headings; group names stay available to assistive technology. */
 .nav-label {
-  padding: 0 var(--bp-space-xs) var(--bp-space-2xs);
-  color: color-mix(in srgb, var(--bp-on-brand-subtle) 70%, transparent);
+  position: absolute;
+  width: 1px;
+  height: 1px;
+  overflow: hidden;
+  clip: rect(0, 0, 0, 0);
   white-space: nowrap;
 }
@@ -193,5 +220,5 @@
 .nav-list {
   display: grid;
-  gap: var(--bp-space-2xs);
+  gap: 6px;
   margin: 0;
   padding: 0;
@@ -206,13 +233,13 @@
   gap: var(--bp-space-sm);
   min-height: 40px;
-  padding: var(--bp-space-xs);
+  padding: 10px;
   border: 0;
-  border-inline-start: 2px solid transparent;
-  border-radius: var(--bp-radius-sm);
-  color: var(--bp-on-brand-subtle);
+  border-radius: var(--bp-radius-md);
+  color: var(--bp-on-brand-muted);
   background: transparent;
-  font-size: 13px;
-  font-weight: 500;
-  line-height: 18px;
+  font-size: 12px;
+  font-weight: 600;
+  line-height: 16px;
+  letter-spacing: 0.2px;
   text-align: start;
   text-decoration: none;
@@ -222,12 +249,11 @@

 .nav-link:hover {
-  color: var(--bp-on-brand);
-  background: var(--bp-brand-hover);
+  color: var(--bp-on-primary);
+  background: var(--bp-secondary);
 }

 .nav-link--active {
-  border-inline-start-color: var(--bp-accent);
-  color: var(--bp-on-brand);
-  background: var(--bp-brand-hover);
+  color: var(--bp-on-primary);
+  background: var(--bp-secondary);
 }

@@ -236,8 +262,66 @@
 }

-.nav-link__label {
+.nav-link__label,
+.sidebar-collapse__label {
   min-width: 0;
   overflow: hidden;
   text-overflow: ellipsis;
+  white-space: nowrap;
+}
+
+.sidebar__footer {
+  display: grid;
+  flex: none;
+  gap: var(--bp-space-sm);
+}
+
+.sidebar__identity {
+  display: flex;
+  min-width: 0;
+  align-items: center;
+  gap: var(--bp-space-sm);
+  padding: var(--bp-space-sm) 6px 0;
+  border-block-start: 1px solid var(--bp-secondary);
+}
+
+.sidebar__avatar {
+  display: inline-grid;
+  flex: none;
+  inline-size: 36px;
+  block-size: 36px;
+  place-items: center;
+  border-radius: var(--bp-radius-full);
+  color: var(--bp-on-accent);
+  background: var(--bp-accent);
+  font-size: 12px;
+  font-weight: 600;
+  line-height: 16px;
+}
+
+.sidebar__person {
+  display: grid;
+  min-width: 0;
+}
+
+.sidebar__name {
+  overflow: hidden;
+  color: var(--bp-on-primary);
+  font-size: 12px;
+  font-weight: 600;
+  line-height: 16px;
+  text-overflow: ellipsis;
+  white-space: nowrap;
+  unicode-bidi: plaintext;
+}
+
+.sidebar__role {
+  overflow: hidden;
+  color: var(--bp-on-brand-muted);
+  font-family: var(--bp-font-mono);
+  font-size: 11px;
+  line-height: 16px;
+  letter-spacing: 0.2px;
+  text-overflow: ellipsis;
+  text-transform: uppercase;
   white-space: nowrap;
 }
@@ -258,5 +342,5 @@
   align-items: center;
   gap: var(--bp-space-md);
-  padding: 0 var(--bp-space-lg);
+  padding: 0 var(--bp-space-xl);
   border-bottom: 1px solid var(--bp-outline-variant);
   background: var(--bp-surface);
@@ -265,92 +349,124 @@
 .topbar__breadcrumb {
   min-width: 0;
-  margin-inline-end: auto;
-}
-
-.topbar__trail {
-  display: flex;
-  align-items: center;
-  gap: var(--bp-space-sm);
-  padding: 0;
-  margin: 0;
-  list-style: none;
-}
-
-.topbar__trail li {
+  /* Logical margin keeps the breadcrumb on the reading-start side in both directions. */
+  margin-block: 0;
+  margin-inline: 0 auto;
+}
+
+.topbar__breadcrumb ol {
   display: flex;
   min-width: 0;
   align-items: center;
-  gap: var(--bp-space-sm);
-  white-space: nowrap;
-}
-
-.topbar__trail li:has(a) { flex-shrink: 0; }
-
-.topbar__context {
-  color: var(--bp-text);
-  font-size: 14px;
-  font-weight: 600;
-  line-height: 20px;
-}
-
-.topbar__divider { color: var(--bp-outline); }
-
-.topbar__current {
-  overflow: hidden;
-  color: var(--bp-muted);
-  font-size: 13px;
-  text-overflow: ellipsis;
-}
-
-.topbar__actions { flex-shrink: 0; }
-.topbar__actions:empty { display: none; }
-
-.topbar__account {
+  gap: var(--bp-space-xs);
+  margin: 0;
+  padding: 0;
+  list-style: none;
+}
+
+.topbar__breadcrumb li {
   display: flex;
   min-width: 0;
   align-items: center;
+  gap: var(--bp-space-xs);
+  color: var(--bp-muted);
+  font-size: 12px;
+  font-weight: 600;
+  line-height: 16px;
+  letter-spacing: 0.2px;
+  white-space: nowrap;
+}
+
+.topbar__breadcrumb a { color: inherit; text-decoration: none; }
+.topbar__breadcrumb a:hover { color: var(--bp-text); }
+.topbar__breadcrumb .topbar__current { color: var(--bp-text); }
+.topbar__breadcrumb .topbar__current span { overflow: hidden; text-overflow: ellipsis; }
+.topbar__divider { color: var(--bp-muted); }
+
+.topbar__tools {
+  display: flex;
+  flex: none;
+  align-items: center;
   gap: var(--bp-space-sm);
-  padding-inline-start: var(--bp-space-md);
-  border-inline-start: 1px solid var(--bp-outline-variant);
-}
-
-.topbar__avatar {
+}
+
+.topbar__icon-button {
+  position: relative;
   display: inline-grid;
   flex: none;
-  width: 32px;
-  height: 32px;
+  inline-size: 36px;
+  block-size: 36px;
   place-items: center;
+  border: 1px solid var(--bp-outline-variant);
+  border-radius: var(--bp-radius-md);
+  color: var(--bp-text);
+  background: var(--bp-surface);
+  transition: background-color var(--bp-duration-state) ease-out;
+}
+
+.topbar__icon-button:hover { background: var(--bp-surface-subtle); }
+
+.topbar__dot {
+  position: absolute;
+  inset-block-start: 8px;
+  inset-inline-end: 8px;
+  inline-size: 8px;
+  block-size: 8px;
   border-radius: var(--bp-radius-full);
+  background: var(--bp-accent);
+}
+
+.topbar__role-chip {
+  display: inline-flex;
+  align-items: center;
+  gap: var(--bp-space-xs);
+  padding: 6px var(--bp-space-sm);
+  border: 1px solid var(--bp-outline-variant);
+  border-radius: var(--bp-radius-md);
+  color: var(--bp-text);
+  background: var(--bp-canvas);
+  font-family: var(--bp-font-mono);
+  font-size: 11px;
+  font-weight: 500;
+  line-height: 16px;
+  letter-spacing: 0.2px;
+  text-transform: uppercase;
+  white-space: nowrap;
+}
+
+.topbar__role-dot {
+  inline-size: 8px;
+  block-size: 8px;
+  border-radius: var(--bp-radius-full);
+  background: var(--bp-success);
+}
+
+.topbar__actions {
+  display: contents;
+}
+
+/* Primary top-bar action (rendered by the page through TopbarActions). */
+.bp-topbar-action {
+  display: inline-flex;
+  flex: none;
+  align-items: center;
+  gap: var(--bp-space-xs);
+  min-block-size: 36px;
+  padding: var(--bp-space-xs) var(--bp-space-md);
+  border: 0;
+  border-radius: var(--bp-radius-md);
   color: var(--bp-on-primary);
   background: var(--bp-primary);
   font-size: 12px;
-  font-weight: 500;
-  letter-spacing: 0.01em;
-}
-
-.topbar__identity {
-  display: grid;
-  min-width: 0;
-}
-
-.topbar__user {
-  min-width: 0;
-  max-width: 220px;
-  overflow: hidden;
-  color: var(--bp-text);
-  font-size: 14px;
   font-weight: 600;
-  line-height: 18px;
-  text-overflow: ellipsis;
-  white-space: nowrap;
-}
-
-.topbar__role {
-  color: var(--bp-muted);
-  font-size: 11px;
-  font-weight: 600;
-  line-height: 14px;
-  letter-spacing: 0.03em;
-}
+  line-height: 16px;
+  letter-spacing: 0.2px;
+  text-decoration: none;
+  white-space: nowrap;
+  cursor: pointer;
+  transition: background-color var(--bp-duration-state) ease-out;
+}
+
+.bp-topbar-action:hover:not(:disabled) { background: var(--bp-secondary); }
+.bp-topbar-action:disabled { opacity: 0.55; }

 .topbar .topbar__signout {
@@ -361,7 +477,12 @@
   min-height: 36px;
   padding: 0 var(--bp-space-sm);
-  border-color: transparent;
+  border: 1px solid transparent;
+  border-radius: var(--bp-radius-md);
   color: var(--bp-danger);
   background: transparent;
+  font-size: 12px;
+  font-weight: 600;
+  line-height: 16px;
+  cursor: pointer;
 }

@@ -390,22 +511,23 @@

 .main-content {
-  width: min(1400px, 100%);
+  width: min(var(--bp-content-max), 100%);
   margin: 0 auto;
-  padding: var(--bp-space-lg) var(--bp-space-lg) 64px;
+  padding: var(--bp-space-xl) var(--bp-space-xl) 64px;
 }

 .main-content:focus { outline: none; }

-/* Rail (collapsed sidebar) ------------------------------------------------ */
+/* Rail (collapsed sidebar, the design default) ----------------------------- */
 .app-shell--rail { --bp-shell-sidebar: var(--bp-sidebar-rail); }

 @media (min-width: 821px) {
-  .app-shell--rail .brand { flex-direction: column; justify-content: center; gap: var(--bp-space-2xs); padding-inline: 0; }
-  .app-shell--rail .sidebar-collapse { margin-inline-start: 0; }
-  .app-shell--rail .brand__text,
-  .app-shell--rail .nav-label { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0, 0, 0, 0); white-space: nowrap; }
-  .app-shell--rail .sidebar nav { padding-inline: var(--bp-space-xs); gap: var(--bp-space-md); }
-  .app-shell--rail .nav-link { justify-content: center; padding-inline: 0; }
-  .app-shell--rail .nav-link__label { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0, 0, 0, 0); }
+  .app-shell--rail .brand { justify-content: center; padding-inline: 0; }
+  .app-shell--rail .brand__text { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0, 0, 0, 0); white-space: nowrap; }
+  .app-shell--rail .nav-link,
+  .app-shell--rail .sidebar-collapse { justify-content: center; padding-inline: 0; }
+  .app-shell--rail .nav-link__label,
+  .app-shell--rail .sidebar-collapse__label,
+  .app-shell--rail .sidebar__person { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0, 0, 0, 0); }
+  .app-shell--rail .sidebar__identity { justify-content: center; padding-inline: 0; }
 }

@@ -435,5 +557,5 @@
     display: block;
     border: 0;
-    background: rgb(20 34 56 / 0.5);
+    background: var(--bp-scrim);
   }

@@ -447,4 +569,7 @@
   }

+  .topbar__tools { gap: var(--bp-space-xs); }
+  .topbar__role-chip { display: none; }
+
   .main-content {
     padding: var(--bp-space-md) var(--bp-space-md) 48px;
@@ -452,29 +577,28 @@
 }

-@media (max-width: 1199px) {
-  .topbar { flex-wrap: wrap; }
-  .topbar__actions {
-    order: 2;
-    flex: 0 0 100%;
-    padding-block-end: var(--bp-space-xs);
-  }
+@media (max-width: 1100px) and (min-width: 821px) {
+  .topbar__role-chip { display: none; }
 }

 @media (max-width: 600px) {
-  .topbar { gap: var(--bp-space-sm); }
-  .topbar__breadcrumb { order: 1; flex: 0 0 100%; }
-  .topbar__trail li:first-child { display: none; }
-  .topbar__trail li:nth-child(2) .topbar__divider,
-  .topbar__identity { display: none; }
-  .topbar__account { margin-inline-start: auto; padding-inline-start: 0; border-inline-start: 0; }
-  .topbar .topbar__signout { padding: 0 var(--bp-space-xs); }
+  .topbar__context,
+  .topbar__step { display: none; }
+  .topbar__breadcrumb .topbar__current .topbar__divider { display: none; }
+  .bp-topbar-action span { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0, 0, 0, 0); white-space: nowrap; }
+  .bp-topbar-action { min-inline-size: 44px; min-block-size: 44px; justify-content: center; padding: 0; }
+  .topbar .topbar__signout span { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0, 0, 0, 0); white-space: nowrap; }
+  .topbar .topbar__signout { min-width: 44px; min-height: 44px; justify-content: center; padding: 0; }
+  .topbar__icon-button { inline-size: 44px; block-size: 44px; }
 }

 @media (max-width: 400px) {
-  .topbar .topbar__signout span { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0, 0, 0, 0); white-space: nowrap; }
-  .topbar .topbar__signout { min-width: 44px; min-height: 44px; justify-content: center; }
+  /* Very narrow phones keep 44px targets: the tools wrap below the menu button instead of shrinking. */
+  .topbar { flex-wrap: wrap; row-gap: var(--bp-space-2xs); padding-block: var(--bp-space-2xs); }
+  .topbar__breadcrumb { display: none; }
+  .topbar__tools { flex: 1 1 auto; flex-wrap: wrap; justify-content: flex-end; margin-inline-start: auto; }
 }

 @media (prefers-reduced-motion: reduce) {
+  *, *::before, *::after { animation-duration: 0.01ms !important; transition-duration: 0.01ms !important; }
   .sidebar,
   .shell-content {
@@ -664,5 +788,5 @@

 .foundation-card, .api-card { padding: var(--bp-space-lg); }
-.foundation-card--primary { color: var(--bp-on-brand-subtle); background: var(--bp-brand-surface); border-color: var(--bp-brand-surface); }
+.foundation-card--primary { color: var(--bp-on-brand-muted); background: var(--bp-primary); border-color: var(--bp-primary); }
 .foundation-card h2, .api-card h2, .section-heading h2 { margin: var(--bp-space-sm) 0 var(--bp-space-xs); color: inherit; }
 .foundation-card p, .api-card p { margin: 0; color: inherit; }
@@ -711,7 +835,6 @@
    positions and directional glyphs, which have no logical form, use :dir(rtl). */
 :root:lang(ar) {
-  /* Local/system Arabic faces only; no external font download. */
-  font-family: "Noto Sans Arabic", "Segoe UI", Tahoma, "Geeza Pro", Arial, system-ui, sans-serif;
-  --bp-font-mono: "JetBrains Mono", ui-monospace, Consolas, "Segoe UI", Tahoma, monospace;
+  /* Arabic glyphs come from the locally hosted Noto Kufi Arabic face (fonts.css); Latin values keep Manrope. */
+  font-family: var(--bp-font-sans);
 }
 /* Letter-spacing breaks Arabic cursive joining, so tracking never applies to Arabic text. */
@@ -732,23 +855,17 @@
 }

-.language-switcher { display: inline-flex; flex: none; gap: 2px; padding: 2px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-full); background: var(--bp-surface); }
-.language-switcher__option { min-block-size: 32px; min-inline-size: 44px; padding: 0 var(--bp-space-sm); border: 0; border-radius: var(--bp-radius-full); color: var(--bp-muted); background: transparent; font: inherit; font-size: 13px; font-weight: 500; line-height: 1; cursor: pointer; }
-.language-switcher__option[lang="ar"] { font-family: "Noto Sans Arabic", "Segoe UI", Tahoma, "Geeza Pro", Arial, sans-serif; }
-.language-switcher__option:hover { color: var(--bp-text); background: var(--bp-surface-hover); }
+/* Language switch: "translate · EN / العربية" pill from the designs; the pressed option is the active language. */
+.theme-selector { flex: none; min-block-size: 36px; max-inline-size: 88px; padding-inline: var(--bp-space-2xs); border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); color: var(--bp-text); background: var(--bp-surface); font: inherit; font-size: 12px; cursor: pointer; }
+@media (pointer: coarse), (max-width: 820px) { .theme-selector { min-block-size: 44px; } }
+.language-switcher { display: inline-flex; flex: none; align-items: center; gap: 2px; padding: 2px var(--bp-space-2xs) 2px var(--bp-space-xs); border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); color: var(--bp-text); background: var(--bp-surface); }
+.language-switcher__icon { margin-inline-end: 2px; color: var(--bp-muted); }
+.language-switcher__item { display: inline-flex; align-items: center; gap: 2px; }
+.language-switcher__divider { color: var(--bp-outline-hover); font-size: 12px; }
+.language-switcher__option { min-block-size: 30px; min-inline-size: 36px; padding: 0 var(--bp-space-xs); border: 0; border-radius: var(--bp-radius-sm); color: var(--bp-muted); background: transparent; font: inherit; font-size: 12px; font-weight: 600; line-height: 1; letter-spacing: 0.2px; cursor: pointer; transition: background-color var(--bp-duration-state) ease-out, color var(--bp-duration-state) ease-out; }
+.language-switcher__option[lang="ar"] { font-family: "Noto Kufi Arabic", var(--bp-font-sans); }
+.language-switcher__option:hover { color: var(--bp-text); background: var(--bp-surface-subtle); }
 .language-switcher__option[aria-pressed="true"] { color: var(--bp-on-primary); background: var(--bp-primary); }
-@media (pointer: coarse), (max-width: 820px) { .language-switcher__option { min-block-size: 44px; } }
-
-.appearance-controls { display: flex; flex: none; align-items: center; gap: var(--bp-space-xs); }
-.theme-selector {
-  min-block-size: 36px;
-  padding-inline: var(--bp-space-2xs);
-  border: 1px solid var(--bp-outline);
-  border-radius: var(--bp-radius-md);
-  color: var(--bp-text);
-  background: var(--bp-surface);
-  font-size: 12px;
-  cursor: pointer;
-}
-@media (pointer: coarse), (max-width: 820px) { .theme-selector { min-block-size: 44px; } }
+@media (pointer: coarse), (max-width: 820px) { .language-switcher__option { min-block-size: 44px; min-inline-size: 44px; } }
+@media (max-width: 400px) { .language-switcher__icon { display: none; } .language-switcher { padding-inline: 2px; } }

 /* Visual identity layer ---------------------------------------------------- */
@@ -759,20 +876,20 @@

 /* Role banner: one local photograph under a navy overlay; the heading and role badge carry the meaning. */
-.bp-role-banner { position: relative; isolation: isolate; display: grid; align-content: end; min-block-size: 176px; overflow: hidden; padding: var(--bp-space-lg); border-radius: var(--bp-radius-lg); color: var(--bp-on-brand); background: var(--bp-brand-surface); box-shadow: var(--bp-shadow-card); }
+.bp-role-banner { position: relative; isolation: isolate; display: grid; align-content: end; min-block-size: 176px; overflow: hidden; padding: var(--bp-space-lg); border-radius: var(--bp-radius-lg); color: var(--bp-on-primary); background: var(--bp-primary); box-shadow: var(--bp-shadow-card); }
 .bp-role-banner__photo, .bp-role-banner__photo img { position: absolute; inset: 0; display: block; inline-size: 100%; block-size: 100%; object-fit: cover; }
 .bp-role-banner__photo { z-index: -2; }
-.bp-role-banner::before { content: ''; position: absolute; inset: 0; z-index: -1; background: linear-gradient(to right, var(--bp-overlay-strong) 0%, rgb(20 34 56 / 0.8) 45%, var(--bp-overlay-soft) 100%); }
-.bp-role-banner:dir(rtl)::before { background: linear-gradient(to left, var(--bp-overlay-strong) 0%, rgb(20 34 56 / 0.8) 45%, var(--bp-overlay-soft) 100%); }
+.bp-role-banner::before { content: ''; position: absolute; inset: 0; z-index: -1; background: linear-gradient(to right, var(--bp-overlay-strong) 0%, rgb(19 44 40 / 0.8) 45%, var(--bp-overlay-soft) 100%); }
+.bp-role-banner:dir(rtl)::before { background: linear-gradient(to left, var(--bp-overlay-strong) 0%, rgb(19 44 40 / 0.8) 45%, var(--bp-overlay-soft) 100%); }
 .bp-role-banner::after { content: ''; position: absolute; inset-inline: 0; inset-block-end: 0; block-size: 3px; background: var(--bp-accent); }
 .bp-role-banner__content { display: grid; justify-items: start; gap: var(--bp-space-2xs); max-inline-size: 640px; }
-.bp-role-banner :is(h1, h2) { margin: var(--bp-space-xs) 0 0; color: var(--bp-on-brand); font-size: 26px; line-height: 32px; text-wrap: balance; }
+.bp-role-banner :is(h1, h2) { margin: var(--bp-space-xs) 0 0; color: var(--bp-on-primary); font-size: 26px; line-height: 32px; text-wrap: balance; }
 .bp-role-banner p { margin: 0; color: rgb(255 255 255 / 0.86); }
 .bp-role-banner .eyebrow { color: var(--bp-accent); }
-.bp-role-banner__badge { display: inline-flex; align-items: center; gap: 6px; padding: var(--bp-space-2xs) 10px; border: 1px solid rgb(255 255 255 / 0.22); border-radius: var(--bp-radius-full); color: var(--bp-on-brand); background: rgb(255 255 255 / 0.1); font-size: 12px; font-weight: 600; line-height: 16px; }
+.bp-role-banner__badge { display: inline-flex; align-items: center; gap: 6px; padding: var(--bp-space-2xs) 10px; border: 1px solid rgb(255 255 255 / 0.22); border-radius: var(--bp-radius-full); color: var(--bp-on-primary); background: rgb(255 255 255 / 0.1); font-size: 12px; font-weight: 600; line-height: 16px; }
 .bp-role-banner--orange .bp-role-banner__badge { border-color: var(--bp-accent); color: var(--bp-on-accent); background: var(--bp-accent); }
 .bp-role-banner :focus-visible { outline-color: var(--bp-accent); }
 @media (max-width: 767px) {
   .bp-role-banner { min-block-size: 148px; padding: var(--bp-space-md); }
-  .bp-role-banner::before, .bp-role-banner:dir(rtl)::before { background: rgb(20 34 56 / 0.86); }
+  .bp-role-banner::before, .bp-role-banner:dir(rtl)::before { background: rgb(19 44 40 / 0.86); }
   .bp-role-banner :is(h1, h2) { font-size: 22px; line-height: 28px; }
 }
@@ -781,5 +898,5 @@
 .bp-role-banner--cover .bp-role-banner__badge { margin-block-end: var(--bp-space-xs); }
 .bp-role-banner--cover :is(h1, h2) { font-size: 30px; line-height: 38px; letter-spacing: -0.02em; }
-.bp-role-banner--plain { background: var(--bp-brand-surface) repeating-linear-gradient(90deg, rgb(255 255 255 / 0.04) 0 1px, transparent 1px 48px), repeating-linear-gradient(0deg, rgb(255 255 255 / 0.04) 0 1px, transparent 1px 48px); }
+.bp-role-banner--plain { background: var(--bp-primary) repeating-linear-gradient(90deg, rgb(255 255 255 / 0.04) 0 1px, transparent 1px 48px), repeating-linear-gradient(0deg, rgb(255 255 255 / 0.04) 0 1px, transparent 1px 48px); }
 .bp-role-banner--plain::before { display: none; }
 @media (max-width: 767px) {
@@ -787,10 +904,10 @@
   .bp-role-banner--cover :is(h1, h2) { font-size: 24px; line-height: 30px; }
 }
-.bp-role-icon { display: inline-grid; flex: none; inline-size: var(--bp-icon-tile); block-size: var(--bp-icon-tile); place-items: center; border-radius: var(--bp-radius-md); color: var(--bp-primary); background: var(--bp-primary-container); }
+.bp-role-icon { display: inline-grid; flex: none; inline-size: var(--bp-icon-tile); block-size: var(--bp-icon-tile); place-items: center; border-radius: var(--bp-radius-md); color: var(--bp-action); background: var(--bp-primary-container); }
 .bp-role-icon--orange { color: var(--bp-on-accent-container); background: var(--bp-accent-container); }

 /* Record rows: a semantic icon tile beside an existing list entry (RFQs, orders, shipments, messages). */
 .rfq-list > li.bp-record { position: relative; padding-inline-start: calc(var(--bp-space-md) + var(--bp-icon-tile) + var(--bp-space-sm)); }
-.bp-record__icon { position: absolute; inset-block-start: var(--bp-space-md); inset-inline-start: var(--bp-space-md); display: grid; inline-size: var(--bp-icon-tile); block-size: var(--bp-icon-tile); place-items: center; border-radius: var(--bp-radius-md); color: var(--bp-primary); background: var(--bp-primary-container); transition: background-color var(--bp-duration-state) ease-out, color var(--bp-duration-state) ease-out; }
+.bp-record__icon { position: absolute; inset-block-start: var(--bp-space-md); inset-inline-start: var(--bp-space-md); display: grid; inline-size: var(--bp-icon-tile); block-size: var(--bp-icon-tile); place-items: center; border-radius: var(--bp-radius-md); color: var(--bp-action); background: var(--bp-primary-container); transition: background-color var(--bp-duration-state) ease-out, color var(--bp-duration-state) ease-out; }
 .rfq-list > li.bp-record:hover .bp-record__icon { color: var(--bp-on-accent-container); background: var(--bp-accent-container); }
 .bp-meta { display: flex; align-items: center; gap: 6px; }
@@ -804,5 +921,5 @@
 /* Table lead cell: glyph + title; completed Projects are visibly quieter than active ones. */
 .bp-table__lead { display: inline-flex; align-items: center; gap: var(--bp-space-sm); min-width: 0; }
-.bp-thumb { display: inline-grid; flex: none; inline-size: 32px; block-size: 32px; place-items: center; border-radius: var(--bp-radius-md); color: var(--bp-primary); background: var(--bp-primary-container); }
+.bp-thumb { display: inline-grid; flex: none; inline-size: 32px; block-size: 32px; place-items: center; border-radius: var(--bp-radius-md); color: var(--bp-action); background: var(--bp-primary-container); }
 .bp-thumb--accent { color: var(--bp-on-accent-container); background: var(--bp-accent-container); }
 .bp-table tbody tr.bp-row--completed .bp-thumb { color: var(--bp-muted); background: var(--bp-surface-subtle); }
@@ -835,4 +952,2 @@
   .bp-skeleton { animation: none; }
 }
-
-.topbar__notifications { flex: none; display: inline-flex; align-items: center; gap: var(--bp-space-2xs); padding-inline: var(--bp-space-xs); text-decoration: none; }
````

## web/src/styles/tokens.css

````diff
---
+++
@@ -1,10 +1,10 @@
 /*
- * BuildPro Web tokens — aligned with the Stitch "BuildPro - Design System"
- * (shared project). Brand navy follows the Stitch value #142238;
- * the proposed docs value (#0F172A) is reconciled here, in the Web presentation layer only.
- * Legacy --bp-* names are kept so existing feature styles inherit the new values.
+ * BuildPro Web tokens — Architectural UI (forest green, refined gold, off-white canvas).
+ * Values follow the "BuildPro Enterprise UI/UX Redesign" Stitch screens (Premium Login, Executive Dashboard,
+ * Projects Portfolio, Project Details and Explorations A–C). Legacy --bp-* names are kept and remapped so every
+ * existing feature style inherits the new palette without per-feature rewrites.
  */
 :root {
-  font-family: Inter, ui-sans-serif, system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif;
+  font-family: var(--bp-font-sans);
   color-scheme: light;
   color: var(--bp-text);
@@ -14,66 +14,83 @@
   -webkit-font-smoothing: antialiased;

-  /* Stitch colour roles */
-  --bp-primary: light-dark(#142238, #b7ceff);
-  --bp-on-primary: light-dark(#ffffff, #132341);
-  --bp-primary-hover: light-dark(#233147, #d4e1ff);
+  /* Typefaces (locally hosted; see fonts.css). Arabic glyphs fall through to Noto Kufi Arabic. */
+  --bp-font-sans: "Manrope", "Noto Kufi Arabic", ui-sans-serif, system-ui, "Segoe UI", Tahoma, sans-serif;
+  --bp-font-display: "Radio Canada Big", "Noto Kufi Arabic", "Manrope", ui-sans-serif, system-ui, sans-serif;
+  --bp-font-mono: "Geist Mono", "Noto Kufi Arabic", ui-monospace, SFMono-Regular, Consolas, monospace;

-  /* Navy surfaces retain light text in both modes. */
-  --bp-brand-surface: light-dark(#142238, #111b2a);
-  --bp-brand-hover: light-dark(#233147, #24354b);
-  --bp-on-brand: #ffffff;
-  --bp-on-brand-subtle: #ecf0ff;
-  --bp-primary-container: light-dark(#ecf0ff, #263855);
-  --bp-on-primary-container: light-dark(#0d1c31, #dce7ff);
-  --bp-accent: #f59e0b;
-  --bp-on-accent: #142238;
-  --bp-accent-hover: #ee9800;
-  --bp-accent-container: light-dark(#ffeede, #483219);
-  --bp-on-accent-container: light-dark(#472a00, #ffdeb3);
-  --bp-surface-subtle: light-dark(#eff1f4, #202e42);
-  --bp-on-surface-subtle: light-dark(#44474a, #d0d9e7);
-  --bp-surface-hover: light-dark(#e8ecf1, #2b3c53);
-  --bp-on-surface-variant: light-dark(#44474d, #bbc9da);
-  --bp-outline: light-dark(#8e9194, #8296af);
-  --bp-outline-variant: light-dark(#e0e3e6, #3d4e65);
-  --bp-outline-hover: light-dark(#c4c7ca, #687e99);
-  --bp-success-container: light-dark(#dcfce7, #203d31);
-  --bp-on-success-container: light-dark(#003916, #bbf0ce);
-  --bp-error-container: light-dark(#ffedea, #492927);
-  --bp-on-error-container: light-dark(#690005, #ffd3cd);
-  --bp-warning-container: light-dark(#ffeede, #483219);
-  --bp-on-warning-container: light-dark(#472a00, #ffdeb3);
-  --bp-info-container: light-dark(#ecf0ff, #263855);
-  --bp-on-info-container: light-dark(#0d1c31, #dce7ff);
+  /* Colour roles */
+  --bp-primary: #132c28;
+  --bp-on-primary: #ffffff;
+  --bp-primary-hover: #25473e;
+  --bp-secondary: #25473e;
+  --bp-hero-elevated: #1c3531;
+  --bp-on-brand-muted: #dbf7f0;
+  --bp-action: light-dark(#132c28, #addbc9);
+  --bp-action-hover: light-dark(#25473e, #d2eee4);
+  --bp-control: light-dark(#132c28, #aed8c8);
+  --bp-control-hover: light-dark(#25473e, #c5e5d8);
+  --bp-on-control: light-dark(#ffffff, #132c28);
+  --bp-primary-container: light-dark(#dbf7f0, #243f36);
+  --bp-on-primary-container: light-dark(#06201c, #dbf7f0);
+  --bp-accent: #e6ae55;
+  --bp-on-accent: #172b26;
+  --bp-accent-hover: #d99c3c;
+  --bp-accent-container: light-dark(#ffeedb, #45341e);
+  --bp-on-accent-container: light-dark(#442c00, #ffe4bd);
+  --bp-surface-subtle: light-dark(#ecf2ef, #23322e);
+  --bp-on-surface-subtle: light-dark(#424846, #c3d2cc);
+  --bp-surface-hover: light-dark(#e2e3e0, #30413b);
+  --bp-surface-highlighted: light-dark(#fffdf8, #30291f);
+  --bp-on-surface-variant: light-dark(#55645e, #adbbb5);
+  --bp-outline: light-dark(#727876, #81958d);
+  --bp-outline-variant: light-dark(#e0e5df, #3a4c45);
+  --bp-outline-hover: light-dark(#c1c8c5, #60746b);
+  --bp-success-container: light-dark(#e3f5ec, #233b2e);
+  --bp-on-success-container: light-dark(#0e3b28, #b2e5c6);
+  --bp-success-border: light-dark(#b9dcc9, #456d57);
+  --bp-error-container: light-dark(#ffedea, #482925);
+  --bp-on-error-container: light-dark(#410002, #ffd4ce);
+  --bp-error-border: light-dark(#f2b8b5, #86504a);
+  --bp-warning-container: light-dark(#fff3dc, #43341f);
+  --bp-on-warning-container: light-dark(#442c00, #ffe3ac);
+  --bp-warning-border: light-dark(#f0d59f, #786044);
+  --bp-warning-hover: light-dark(#ffe8bd, #533f25);
+  --bp-info-container: light-dark(#e4efea, #243b36);
+  --bp-on-info-container: light-dark(#132c28, #c6e5da);

-  /* Legacy names mapped to Stitch values */
+  /* Legacy names mapped to the new values */
   --bp-navy: var(--bp-primary);
   --bp-navy-soft: var(--bp-primary-hover);
   --bp-amber: var(--bp-accent);
   --bp-amber-soft: var(--bp-accent-container);
-  --bp-canvas: light-dark(#f5f7fa, #101a29);
-  --bp-surface: light-dark(#ffffff, #182537);
-  --bp-text: light-dark(#142238, #edf2fa);
-  --bp-muted: light-dark(#5c5e65, #b1c0d3);
-  --bp-disabled: light-dark(#8e9194, #8296af);
+  --bp-canvas: light-dark(#f4f5f2, #111b18);
+  --bp-surface: light-dark(#ffffff, #1a2723);
+  --bp-text: light-dark(#172b26, #e5eee9);
+  --bp-muted: var(--bp-on-surface-variant);
+  --bp-disabled: light-dark(#8b9591, #8b9e95);
   --bp-border: var(--bp-outline-variant);
-  --bp-success: light-dark(#15803d, #92d8ac);
-  --bp-warning: light-dark(#a76a00, #f1c477);
-  --bp-danger: light-dark(#dc2626, #ffb4a9);
-  --bp-info: light-dark(#233147, #d4e1ff);
-  --bp-focus: var(--bp-primary);
-  --bp-focus-ring: color-mix(in srgb, var(--bp-focus) 15%, transparent);
+  --bp-success: light-dark(#1e6b4b, #8ed4aa);
+  --bp-warning: light-dark(#9d6e19, #f1c477);
+  --bp-danger: light-dark(#ba1a1a, #ffb4a9);
+  --bp-info: var(--bp-action-hover);
+  --bp-on-status: light-dark(#fff, #172b26);
+  --bp-danger-hover: light-dark(#93000a, #ffd0c8);
+  --bp-focus: var(--bp-action);

   /* Shape, elevation and motion */
-  --bp-radius-sm: 4px;
+  --bp-radius-sm: 6px;
   --bp-radius-md: 8px;
   --bp-radius-lg: 12px;
+  --bp-radius-xl: 16px;
   --bp-radius-full: 9999px;
-  --bp-shadow-card: 0 1px 2px rgba(20, 34, 56, 0.04);
-  --bp-shadow-hover: 0 2px 6px rgba(20, 34, 56, 0.06);
-  --bp-shadow: 0 8px 24px rgba(20, 34, 56, 0.1);
+  --bp-shadow-card: 0 1px 2px rgba(19, 44, 40, 0.04);
+  --bp-shadow-hover: 0 2px 6px rgba(19, 44, 40, 0.06);
+  --bp-shadow: 0 8px 24px rgba(19, 44, 40, 0.1);
+  --bp-shadow-overlay: 0 25px 50px -12px rgba(19, 44, 40, 0.25);
   --bp-duration-state: 120ms;
-  --bp-duration-enter: 200ms;
+  --bp-duration-enter: 220ms;
+  --bp-duration-exit: 150ms;
   --bp-ease-enter: cubic-bezier(0.2, 0, 0, 1);
+  --bp-ease-exit: cubic-bezier(0.3, 0, 1, 1);

   /* 8-point spacing */
@@ -84,4 +101,5 @@
   --bp-space-lg: 24px;
   --bp-space-xl: 32px;
+  --bp-space-section: 40px;

   /* Icons, interaction and media */
@@ -90,18 +108,24 @@
   --bp-icon-lg: 24px;
   --bp-icon-tile: 40px;
-  --bp-shadow-raised: 0 6px 16px rgba(20, 34, 56, 0.08);
+  --bp-shadow-raised: 0 6px 16px rgba(19, 44, 40, 0.08);
   --bp-duration-press: 80ms;
-  --bp-overlay-strong: rgb(20 34 56 / 0.94);
-  --bp-overlay-soft: rgb(20 34 56 / 0.35);
-  --bp-skeleton-base: light-dark(#eff1f4, #202e42);
-  --bp-skeleton-highlight: light-dark(#e3e7ed, #2b3c53);
+  --bp-overlay-strong: rgb(19 44 40 / 0.94);
+  --bp-overlay-mid: rgb(19 44 40 / 0.8);
+  --bp-overlay-soft: rgb(19 44 40 / 0.35);
+  --bp-scrim: rgb(19 44 40 / 0.4);
+  --bp-skeleton-base: var(--bp-surface-subtle);
+  --bp-skeleton-highlight: light-dark(#e0e8e4, #31453d);

   /* Shell */
   --bp-sidebar-width: 240px;
-  --bp-sidebar-rail: 68px;
+  --bp-sidebar-rail: 72px;
   --bp-topbar-height: 56px;
-  --bp-font-mono: "JetBrains Mono", ui-monospace, SFMono-Regular, Consolas, monospace;
+  --bp-content-max: 1368px;
 }

 :root[data-theme='dark'] { color-scheme: dark; }
 :root[data-theme='system'] { color-scheme: light dark; }
+
+@media print {
+  :root[data-theme] { color-scheme: light; }
+}
````

## web/src/components/BrandTile.jsx

````diff
---
+++
@@ -0,0 +1,25 @@
+// Architectural UI brand marks (decorative; the adjacent "BuildPro" text names the product).
+
+/** Sidebar mark: gold roofline over a white doorway on the secondary green tile. */
+export function RailMark() {
+  return (
+    <span className="bp-rail-mark" aria-hidden="true">
+      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" focusable="false">
+        <path d="M4 20V8L12 4L20 8V20" stroke="var(--bp-accent)" strokeWidth="2" strokeLinecap="square" />
+        <path d="M9 20V12H15V20" stroke="#fff" strokeWidth="1.75" strokeLinecap="square" />
+        <path d="M12 4V12" stroke="var(--bp-accent)" strokeWidth="1.5" />
+      </svg>
+    </span>
+  )
+}
+
+/** Login mark: dark building outline on the gold tile. */
+export function GoldMark() {
+  return (
+    <span className="bp-gold-mark" aria-hidden="true">
+      <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="square" focusable="false">
+        <path d="M3 21h18M5 21V7l7-4 7 4v14M9 21v-6h6v6M9 10h.01M15 10h.01" />
+      </svg>
+    </span>
+  )
+}
````

## web/src/components/Symbol.jsx

````diff
---
+++
@@ -1,13 +1,21 @@
-import { Icon } from './Icon.jsx'
+import { materialSymbols } from './materialSymbols.js'

-const aliases = {
-  apartment: 'building', arrowBack: 'chevronLeft', arrowForward: 'chevronRight', assignment: 'clipboardCheck',
-  calendarToday: 'calendar', description: 'rfq', engineering: 'hardHat',
-  error: 'alertCircle', event: 'calendar', groups: 'users', inventory2: 'package', localShipping: 'delivery',
-  notifications: 'bell', person: 'account', receiptLong: 'orders', requestQuote: 'rfq',
-  schedule: 'clock', storefront: 'store', taskAlt: 'checkCircle', warning: 'alertCircle',
+// Icons that point along the reading direction; they mirror in right-to-left layouts (see .bp-symbol--directional).
+const directional = new Set(['arrowForward', 'arrowBack', 'chevronRight', 'dockToRight', 'dockToLeft', 'logout'])
+
+/**
+ * Decorative Material Symbols Outlined icon rendered as inline SVG (local path data, no icon font).
+ * `filled` selects the FILL=1 variant used for the active navigation item in the designs.
+ * Icons are hidden from assistive technology; the adjacent text or the control's label names the action.
+ */
+export function Symbol({ name, size = 20, filled = false, className = '' }) {
+  const glyph = materialSymbols[name]
+  if (!glyph) return null
+  const classes = ['bp-symbol', directional.has(name) && 'bp-symbol--directional', className].filter(Boolean).join(' ')
+  return (
+    <svg className={classes} width={size} height={size} viewBox="0 -960 960 960" fill="currentColor"
+      aria-hidden="true" focusable="false">
+      <path d={glyph[filled ? 1 : 0]} />
+    </svg>
+  )
 }
-
-export function Symbol({ name, ...props }) {
-  return <Icon name={Object.hasOwn(aliases, name) ? aliases[name] : name} {...props} />
-}
````

## web/src/features/manager-workspace/manager-workspace.css

````diff
---
+++
@@ -4,5 +4,5 @@
 .aw-page--narrow { max-inline-size: 960px; margin-inline: auto; inline-size: 100%; }
 .aw-page--reading { max-inline-size: 1080px; margin-inline: auto; inline-size: 100%; }
-.aw-page h1, .aw-page h2, .aw-page h3, .aw-page h4, .aw-thread h1, .aw-drawer h2, .aw-dialog h2 { margin: 0; font-family: inherit; color: var(--bp-text); }
+.aw-page h1, .aw-page h2, .aw-page h3, .aw-page h4, .aw-thread h1, .aw-drawer h2, .aw-dialog h2 { margin: 0; font-family: var(--bp-font-display); color: var(--bp-text); }
 .aw-page h1 { font-size: clamp(28px, 3vw, 40px); line-height: 1.15; letter-spacing: -0.75px; font-weight: 600; }
 .aw-page h2 { font-size: 22px; line-height: 28px; font-weight: 600; letter-spacing: -0.25px; }
@@ -20,5 +20,5 @@
 .aw-grow { flex: 1 1 auto; min-inline-size: 0; }
 .aw-end { text-align: end; }
-.aw-label { font-family: inherit; font-size: 11px; line-height: 14px; letter-spacing: 0.4px; font-weight: 700; text-transform: uppercase; color: var(--bp-muted); margin: 0; }
+.aw-label { font-family: var(--bp-font-sans); font-size: 11px; line-height: 14px; letter-spacing: 0.4px; font-weight: 700; text-transform: uppercase; color: var(--bp-muted); margin: 0; }
 .aw-lede { font-size: 15px; line-height: 24px; color: var(--bp-on-surface-subtle); max-inline-size: 68ch; }
 .aw-figure { font-family: var(--bp-font-mono); font-size: 28px; line-height: 32px; letter-spacing: -0.5px; font-weight: 500; color: var(--bp-text); }
@@ -48,32 +48,32 @@
 .aw-tile:focus-visible, .aw-person-card:focus-visible, .aw-letter:focus-visible, .aw-segmented button:focus-visible, .aw-tabs button:focus-visible, .aw-task__open:focus-visible,
 .aw-link-btn:focus-visible, .aw-copy:focus-visible, .aw-access__item:focus-visible, .aw-token:focus-visible, .aw-text-link:focus-visible { outline: 2px solid var(--bp-focus); outline-offset: 2px; }
-.aw-btn--primary { background: var(--bp-primary); color: var(--bp-on-primary); }
-.aw-btn--primary:hover:not(:disabled) { background: var(--bp-primary-hover); }
+.aw-btn--primary { background: var(--bp-control); color: var(--bp-on-control); }
+.aw-btn--primary:hover:not(:disabled) { background: var(--bp-control-hover); }
 .aw-btn--secondary { background: var(--bp-surface); color: var(--bp-text); border-color: var(--bp-outline-variant); }
 .aw-btn--secondary:hover:not(:disabled) { background: var(--bp-surface-subtle); border-color: var(--bp-outline-hover); }
 .aw-btn--ghost { background: transparent; color: var(--bp-text); border-color: var(--bp-outline-variant); }
 .aw-btn--ghost:hover:not(:disabled) { background: var(--bp-surface-subtle); }
-.aw-btn--success { background: var(--bp-success); color: var(--bp-on-primary); }
-.aw-btn--success:hover:not(:disabled) { background: var(--bp-primary); }
-.aw-btn--danger { background: var(--bp-danger); color: var(--bp-on-primary); }
-.aw-btn--danger:hover:not(:disabled) { background: var(--bp-danger); }
-.aw-btn--danger-outline { background: var(--bp-surface); color: var(--bp-danger); border-color: var(--bp-danger); }
+.aw-btn--success { background: var(--bp-success); color: var(--bp-on-status); }
+.aw-btn--success:hover:not(:disabled) { background: var(--bp-control); }
+.aw-btn--danger { background: var(--bp-danger); color: var(--bp-on-status); }
+.aw-btn--danger:hover:not(:disabled) { background: var(--bp-danger-hover); }
+.aw-btn--danger-outline { background: var(--bp-surface); color: var(--bp-danger); border-color: var(--bp-error-border); }
 .aw-btn--danger-outline:hover:not(:disabled) { background: var(--bp-error-container); }
-.aw-btn--warning { background: var(--bp-warning-container); color: var(--bp-on-warning-container); border-color: var(--bp-warning); }
-.aw-btn--warning:hover:not(:disabled) { background: var(--bp-warning-container); }
+.aw-btn--warning { background: var(--bp-warning-container); color: var(--bp-on-warning-container); border-color: var(--bp-warning-border); }
+.aw-btn--warning:hover:not(:disabled) { background: var(--bp-warning-hover); }
 .aw-btn--accent { background: var(--bp-accent); color: var(--bp-on-accent); }
 .aw-btn--accent:hover:not(:disabled) { background: var(--bp-accent-hover); }
-.aw-btn--link { min-block-size: auto; padding: 0 4px; border: 0; background: none; color: var(--bp-primary); text-decoration: underline; }
+.aw-btn--link { min-block-size: auto; padding: 0 4px; border: 0; background: none; color: var(--bp-action); text-decoration: underline; }
 .aw-btn--small { min-block-size: 30px; padding: 5px 12px; font-size: 12px; }
 .aw-btn--block { inline-size: 100%; }
 .aw-btn--topbar { min-block-size: 36px; }
 .aw-text-btn, .aw-link-btn { display: inline-flex; align-items: center; gap: 6px; padding: 4px 2px; border: 0; background: none; cursor: pointer;
-  font: 600 12px/16px var(--bp-font-sans); color: var(--bp-primary); text-decoration: none; }
+  font: 600 12px/16px var(--bp-font-sans); color: var(--bp-action); text-decoration: none; }
 .aw-text-btn:hover:not(:disabled) { text-decoration: underline; }
 .aw-text-btn:disabled { opacity: 0.5; cursor: not-allowed; }
 .aw-text-btn--danger { color: var(--bp-danger); }
 .aw-link-btn { display: block; padding: 0; font-size: 15px; text-align: start; color: var(--bp-text); }
-.aw-link-btn:hover { color: var(--bp-primary-hover); text-decoration: underline; }
-.aw-text-link { display: inline-flex; align-items: center; gap: 6px; color: var(--bp-primary); font-weight: 600; font-size: 13px; text-decoration: underline; text-underline-offset: 3px; }
+.aw-link-btn:hover { color: var(--bp-action-hover); text-decoration: underline; }
+.aw-text-link { display: inline-flex; align-items: center; gap: 6px; color: var(--bp-action); font-weight: 600; font-size: 13px; text-decoration: underline; text-underline-offset: 3px; }
 .aw-back { align-self: flex-start; text-decoration: none; }
 .aw-icon-btn { display: inline-grid; place-items: center; flex: none; inline-size: 34px; block-size: 34px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); background: var(--bp-surface); color: var(--bp-text); cursor: pointer; }
@@ -95,5 +95,5 @@
 .aw-badges { display: flex; flex-wrap: wrap; gap: 6px; }

-.aw-avatar { display: inline-grid; place-items: center; flex: none; border-radius: 50%; font-family: inherit; font-weight: 600; letter-spacing: 0; }
+.aw-avatar { display: inline-grid; place-items: center; flex: none; border-radius: 50%; font-family: var(--bp-font-display); font-weight: 600; letter-spacing: 0; }
 .aw-avatar--xs { inline-size: 24px; block-size: 24px; font-size: 10px; border: 2px solid var(--bp-surface); }
 .aw-avatar--sm { inline-size: 30px; block-size: 30px; font-size: 11px; }
@@ -115,10 +115,10 @@
   font: 600 12px/18px var(--bp-font-sans); cursor: pointer; transition: background-color var(--bp-duration-state) ease-out; }
 .aw-chip:hover:not([aria-pressed="true"]) { background: var(--bp-surface-subtle); }
-.aw-chip[aria-pressed="true"] { background: var(--bp-primary); border-color: var(--bp-primary); color: var(--bp-on-primary); }
+.aw-chip[aria-pressed="true"] { background: var(--bp-control); border-color: var(--bp-control); color: var(--bp-on-control); }
 .aw-chip--warning:not([aria-pressed="true"]) { background: var(--bp-warning-container); color: var(--bp-on-warning-container); }
 .aw-chip__count { font-family: var(--bp-font-mono); font-weight: 500; }
 .aw-segmented { display: inline-flex; gap: 2px; padding: 3px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); background: var(--bp-canvas); }
 .aw-segmented button { display: inline-flex; align-items: center; gap: 6px; min-block-size: 28px; padding: 3px 12px; border: 0; border-radius: var(--bp-radius-sm); background: none; color: var(--bp-on-surface-subtle); font: 600 12px/16px var(--bp-font-sans); cursor: pointer; }
-.aw-segmented button[aria-pressed="true"] { background: var(--bp-primary); color: var(--bp-on-primary); }
+.aw-segmented button[aria-pressed="true"] { background: var(--bp-control); color: var(--bp-on-control); }

 /* Search & form fields */
@@ -152,5 +152,5 @@
 .aw-state { display: flex; flex-wrap: wrap; align-items: center; gap: 12px; padding: 18px 20px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-surface); color: var(--bp-on-surface-subtle); }
 .aw-state p { flex: 1 1 240px; margin: 0; }
-.aw-state--error { border-color: var(--bp-danger); background: var(--bp-error-container); color: var(--bp-on-error-container); }
+.aw-state--error { border-color: var(--bp-error-border); background: var(--bp-error-container); color: var(--bp-on-error-container); }
 .aw-state--denied { background: var(--bp-surface-subtle); }
 .aw-spinner { inline-size: 18px; block-size: 18px; border: 2px solid var(--bp-outline-variant); border-block-start-color: var(--bp-primary); border-radius: 50%; animation: aw-spin 0.8s linear infinite; }
@@ -158,5 +158,5 @@
 .aw-empty { display: flex; flex-direction: column; align-items: center; gap: 6px; padding: 48px 24px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-surface); text-align: center; }
 .aw-empty__icon { display: grid; place-items: center; inline-size: 48px; block-size: 48px; margin-block-end: 6px; border-radius: 50%; background: var(--bp-surface-subtle); color: var(--bp-muted); }
-.aw-empty__title { font: 600 18px/24px var(--bp-font-sans); color: var(--bp-text); margin: 0; }
+.aw-empty__title { font: 600 18px/24px var(--bp-font-display); color: var(--bp-text); margin: 0; }
 .aw-empty__message { color: var(--bp-muted); font-size: 13px; max-inline-size: 48ch; margin: 0; }
 .aw-notice { display: flex; align-items: flex-start; gap: 10px; padding: 12px 14px; border-radius: var(--bp-radius-md); background: var(--bp-info-container); color: var(--bp-on-info-container); font-size: 13px; line-height: 20px; }
@@ -193,12 +193,12 @@
 .aw-vignette { position: relative; display: flex; min-block-size: 210px; overflow: hidden; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-primary); color: var(--bp-on-primary); }
 .aw-vignette__image { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; object-fit: cover; }
-.aw-vignette__shade { position: absolute; inset: 0; background: linear-gradient(to top, var(--bp-primary) 0%, var(--bp-overlay-strong) 50%, rgb(19 44 40 / 0.2) 100%); }
+.aw-vignette__shade { position: absolute; inset: 0; background: linear-gradient(to top, var(--bp-primary) 0%, var(--bp-overlay-mid) 50%, rgb(19 44 40 / 0.2) 100%); }
 .aw-vignette__body { position: relative; display: flex; flex-direction: column; justify-content: flex-end; gap: 8px; padding: 24px; inline-size: 100%; }
 .aw-vignette__tag { align-self: flex-start; padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-primary); color: var(--bp-accent); font: 500 11px/16px var(--bp-font-mono); text-transform: uppercase; letter-spacing: 0.4px; }
-.aw-vignette__title { font: 600 18px/24px var(--bp-font-sans); color: #fff; }
-.aw-vignette__figure { display: flex; align-items: baseline; gap: 8px; color: var(--bp-on-brand-subtle); }
+.aw-vignette__title { font: 600 18px/24px var(--bp-font-display); color: #fff; }
+.aw-vignette__figure { display: flex; align-items: baseline; gap: 8px; color: var(--bp-on-brand-muted); }
 .aw-vignette__figure .aw-figure { color: #fff; }
-.aw-vignette__caption { font-size: 12px; line-height: 18px; color: var(--bp-on-brand-subtle); }
-.aw-stack-bar { display: flex; inline-size: 100%; block-size: 8px; overflow: hidden; border-radius: var(--bp-radius-full); background: var(--bp-brand-hover); }
+.aw-vignette__caption { font-size: 12px; line-height: 18px; color: var(--bp-on-brand-muted); }
+.aw-stack-bar { display: flex; inline-size: 100%; block-size: 8px; overflow: hidden; border-radius: var(--bp-radius-full); background: var(--bp-hero-elevated); }
 .aw-stack-bar__accent { background: var(--bp-accent); }
 .aw-stack-bar__soft { background: var(--bp-primary-container); }
@@ -216,5 +216,5 @@
 .aw-photo { position: relative; margin: 0; min-block-size: 180px; overflow: hidden; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-primary); }
 .aw-photo img { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; object-fit: cover; }
-.aw-photo figcaption { position: absolute; inset-block-end: 12px; inset-inline-start: 12px; padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-overlay-strong); color: var(--bp-on-brand-subtle); font: 500 11px/16px var(--bp-font-mono); }
+.aw-photo figcaption { position: absolute; inset-block-end: 12px; inset-inline-start: 12px; padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-overlay-strong); color: var(--bp-on-brand-muted); font: 500 11px/16px var(--bp-font-mono); }
 .aw-photo--tall { min-block-size: 260px; }
 .aw-feature-list { display: flex; flex-wrap: wrap; gap: 8px 20px; font-size: 13px; font-weight: 600; color: var(--bp-on-surface-subtle); }
@@ -240,5 +240,5 @@
 .aw-kanban__head { display: flex; align-items: baseline; gap: 10px; padding-block-end: 12px; border-block-end: 2px solid var(--bp-primary); }
 .aw-kanban__head h2 { flex: 1; }
-.aw-kanban__num { font: 600 28px/34px var(--bp-font-sans); color: var(--bp-muted); }
+.aw-kanban__num { font: 600 28px/34px var(--bp-font-display); color: var(--bp-muted); }
 .aw-kanban__list { display: flex; flex-direction: column; gap: 16px; }
 .aw-kanban__empty { padding: 20px; border: 1px dashed var(--bp-outline-hover); border-radius: var(--bp-radius-md); color: var(--bp-muted); font-size: 13px; text-align: center; }
@@ -316,5 +316,5 @@
 .aw-decision { display: flex; flex-direction: column; gap: 12px; padding: 18px; border-radius: var(--bp-radius-md); background: var(--bp-canvas); border: 1px solid var(--bp-outline-variant); }
 .aw-decision__actions { display: flex; flex-wrap: wrap; justify-content: flex-end; gap: 10px; }
-.aw-conflict { display: flex; flex-wrap: wrap; align-items: center; gap: 12px; padding: 14px 16px; border: 1px solid var(--bp-warning); border-radius: var(--bp-radius-md); background: var(--bp-warning-container); color: var(--bp-on-warning-container); }
+.aw-conflict { display: flex; flex-wrap: wrap; align-items: center; gap: 12px; padding: 14px 16px; border: 1px solid var(--bp-warning-border); border-radius: var(--bp-radius-md); background: var(--bp-warning-container); color: var(--bp-on-warning-container); }
 .aw-conflict > div { flex: 1 1 260px; }

@@ -334,5 +334,5 @@
 .aw-quote--partial { border-style: dashed; border-color: #e2c27f; }
 .aw-quote__head { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 8px; }
-.aw-quote__head h4 { margin: 0; font: 600 16px/22px var(--bp-font-sans); }
+.aw-quote__head h4 { margin: 0; font: 600 16px/22px var(--bp-font-display); }
 .aw-quote__total { display: flex; flex-direction: column; gap: 4px; padding-block-start: 12px; border-block-start: 1px solid var(--bp-outline-variant); }
 .aw-summary__line { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 8px; }
@@ -344,5 +344,5 @@
 .aw-paper__letterhead > div:first-child { display: flex; flex-direction: column; gap: 8px; }
 .aw-paper__chips { display: flex; flex-wrap: wrap; gap: 8px; }
-.aw-paper__title { font-size: 32px !important; line-height: 38px !important; letter-spacing: -0.5px; color: var(--bp-primary) !important; }
+.aw-paper__title { font-size: 32px !important; line-height: 38px !important; letter-spacing: -0.5px; color: var(--bp-action) !important; }
 .aw-paper__subtitle { font-size: 15px; color: var(--bp-on-surface-subtle); }
 .aw-paper__meta { display: grid; gap: 6px; margin: 0; font-size: 12px; }
@@ -359,5 +359,5 @@
 .aw-paper__total { display: flex; flex-wrap: wrap; align-items: flex-end; justify-content: space-between; gap: 16px; }
 .aw-paper__total > div { text-align: end; padding: 14px 18px; border-radius: var(--bp-radius-md); background: var(--bp-primary); color: var(--bp-on-primary); }
-.aw-paper__total .aw-label { color: var(--bp-on-brand-subtle); }
+.aw-paper__total .aw-label { color: var(--bp-on-brand-muted); }
 .aw-paper__total .aw-figure { color: var(--bp-accent); }
 .aw-paper__actions { display: flex; flex-wrap: wrap; gap: 10px; }
@@ -370,5 +370,5 @@
 .aw-timeline { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }
 .aw-timeline__step { position: relative; display: flex; flex-direction: column; gap: 6px; padding: 14px 16px 14px 16px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); background: var(--bp-canvas); }
-.aw-timeline__step--done { border-color: var(--bp-success); background: var(--bp-success-container); }
+.aw-timeline__step--done { border-color: var(--bp-success-border); background: var(--bp-success-container); }
 .aw-timeline__step--current { border-color: var(--bp-primary); box-shadow: inset 0 4px 0 var(--bp-accent); background: var(--bp-surface); }
 .aw-timeline__dot { display: grid; place-items: center; inline-size: 22px; block-size: 22px; border-radius: 50%; border: 2px solid var(--bp-outline-hover); color: var(--bp-success); background: var(--bp-surface); }
@@ -382,17 +382,17 @@
 .aw-qty-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(96px, 1fr)); gap: 8px; margin: 0; }
 .aw-qty-grid div { padding: 8px 10px; border-radius: var(--bp-radius-sm); background: var(--bp-surface-subtle); }
-.aw-qty-grid dt { font-family: inherit; font-size: 10px; font-weight: 700; text-transform: uppercase; letter-spacing: 0.4px; color: var(--bp-muted); }
+.aw-qty-grid dt { font-family: var(--bp-font-sans); font-size: 10px; font-weight: 700; text-transform: uppercase; letter-spacing: 0.4px; color: var(--bp-muted); }
 .aw-qty-grid dd { margin: 0; font-size: 14px; font-weight: 600; }

 /* ARCH-08 Account */
-.aw-cover { position: relative; display: flex; flex-direction: column; justify-content: flex-end; min-block-size: 320px; overflow: hidden; border-radius: var(--bp-radius-lg); background: var(--bp-primary); color: #fff; }
+.aw-cover { position: relative; display: flex; flex-direction: column; justify-content: flex-end; min-block-size: 320px; overflow: hidden; border-radius: var(--bp-radius-xl); background: var(--bp-primary); color: #fff; }
 .aw-cover__image { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; object-fit: cover; }
 .aw-cover__shade { position: absolute; inset: 0; background: linear-gradient(to top, var(--bp-primary) 15%, rgb(19 44 40 / 0.55) 60%, rgb(19 44 40 / 0.15)); }
-.aw-cover__tag { position: absolute; inset-block-start: 16px; inset-inline-end: 16px; padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-overlay-strong); color: var(--bp-on-brand-subtle); font: 500 11px/16px var(--bp-font-mono); }
+.aw-cover__tag { position: absolute; inset-block-start: 16px; inset-inline-end: 16px; padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-overlay-strong); color: var(--bp-on-brand-muted); font: 500 11px/16px var(--bp-font-mono); }
 .aw-cover__identity { position: relative; display: flex; flex-wrap: wrap; align-items: flex-end; gap: 20px; padding: 32px; }
 .aw-cover__text { flex: 1 1 320px; display: flex; flex-direction: column; gap: 10px; }
 .aw-cover__text h1 { color: #fff; }
 .aw-cover__ids { display: flex; flex-wrap: wrap; gap: 8px; }
-.aw-copy { padding: 4px 10px; border: 1px solid rgb(255 255 255 / 0.25); border-radius: var(--bp-radius-sm); background: rgb(19 44 40 / 0.6); color: var(--bp-on-brand-subtle); cursor: copy; font: inherit; overflow-wrap: anywhere; text-align: start; }
+.aw-copy { padding: 4px 10px; border: 1px solid rgb(255 255 255 / 0.25); border-radius: var(--bp-radius-sm); background: rgb(19 44 40 / 0.6); color: var(--bp-on-brand-muted); cursor: copy; font: inherit; overflow-wrap: anywhere; text-align: start; }
 .aw-copy:hover { border-color: var(--bp-accent); }
 .aw-access { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; margin-block-start: 6px !important; }
@@ -400,5 +400,5 @@
 .aw-access__item:hover { border-color: var(--bp-primary); background: var(--bp-canvas); }
 .aw-access__item > span:nth-child(2) { flex: 1; }
-.aw-access__icon { display: grid; place-items: center; inline-size: 36px; block-size: 36px; border-radius: var(--bp-radius-md); background: var(--bp-primary-container); color: var(--bp-primary); }
+.aw-access__icon { display: grid; place-items: center; inline-size: 36px; block-size: 36px; border-radius: var(--bp-radius-md); background: var(--bp-primary-container); color: var(--bp-action); }

 /* SIGNATURE-01 Inbox */
@@ -409,8 +409,8 @@
 .aw-letter { display: grid; grid-template-columns: auto minmax(0, 1fr) auto auto auto; align-items: center; gap: 14px; padding: 16px 18px; color: inherit; text-decoration: none; }
 .aw-letter:hover { background: var(--bp-canvas); }
-.aw-letter__icon { display: grid; place-items: center; inline-size: 40px; block-size: 40px; border-radius: var(--bp-radius-md); background: var(--bp-surface-subtle); color: var(--bp-primary); }
+.aw-letter__icon { display: grid; place-items: center; inline-size: 40px; block-size: 40px; border-radius: var(--bp-radius-md); background: var(--bp-surface-subtle); color: var(--bp-action); }
 .aw-letter__main { min-inline-size: 0; }
 .aw-letter__main .aw-block { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
-.aw-letter__open { display: inline-flex; align-items: center; gap: 4px; font-size: 12px; font-weight: 700; color: var(--bp-primary); }
+.aw-letter__open { display: inline-flex; align-items: center; gap: 4px; font-size: 12px; font-weight: 700; color: var(--bp-action); }
 .aw-guide { overflow: hidden; align-self: start; }
 .aw-guide__image { display: block; inline-size: 100%; block-size: 180px; object-fit: cover; }
@@ -436,5 +436,5 @@
 .aw-message--mine .aw-message__body { border-color: var(--bp-primary); border-start-start-radius: var(--bp-radius-lg); border-start-end-radius: 4px; background: var(--bp-primary); color: var(--bp-on-primary); }
 .aw-message--mine .aw-strong { color: var(--bp-accent); }
-.aw-message--mine .aw-muted { color: var(--bp-on-brand-subtle); }
+.aw-message--mine .aw-muted { color: var(--bp-on-brand-muted); }
 .aw-message__meta { display: flex; gap: 10px; align-items: baseline; font-size: 12px; margin: 0; }
 .aw-message__text { margin: 0; font-size: 15px; line-height: 24px; white-space: pre-wrap; overflow-wrap: anywhere; }
@@ -463,5 +463,5 @@
 /* SIGNATURE-04 Notifications */
 .aw-attention { display: grid; grid-template-columns: auto minmax(0, 1fr); align-items: end; gap: 6px 24px; padding-block-end: 18px; border-block-end: 1px solid var(--bp-outline-variant); }
-.aw-attention__numeral { margin: 0; font-size: clamp(56px, 8vw, 96px); line-height: 0.95; font-weight: 500; color: var(--bp-primary); letter-spacing: -2px; }
+.aw-attention__numeral { margin: 0; font-size: clamp(56px, 8vw, 96px); line-height: 0.95; font-weight: 500; color: var(--bp-action); letter-spacing: -2px; }
 .aw-tabs { grid-column: 1 / -1; display: flex; gap: 24px; margin-block-start: 10px; }
 .aw-tabs button { padding: 0 0 8px; border: 0; border-block-end: 2px solid transparent; background: none; color: var(--bp-muted); font: 600 13px/18px var(--bp-font-sans); cursor: pointer; }
@@ -472,6 +472,6 @@
 .aw-stream__list::before { content: ''; position: absolute; inset-block: 8px; inset-inline-start: 9px; inline-size: 2px; background: var(--bp-outline-variant); }
 .aw-stream__item { position: relative; display: flex; flex-wrap: wrap; align-items: center; gap: 12px 14px; padding: 14px 16px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); background: var(--bp-surface); }
-.aw-stream__item--unread { border-inline-start: 3px solid var(--bp-accent); background: var(--bp-warning-container); }
-.aw-stream__icon { position: absolute; inset-inline-start: -28px; display: grid; place-items: center; inline-size: 22px; block-size: 22px; border-radius: 50%; background: var(--bp-surface); border: 2px solid var(--bp-outline-variant); color: var(--bp-primary); }
+.aw-stream__item--unread { border-inline-start: 3px solid var(--bp-accent); background: var(--bp-surface-highlighted); }
+.aw-stream__icon { position: absolute; inset-inline-start: -28px; display: grid; place-items: center; inline-size: 22px; block-size: 22px; border-radius: 50%; background: var(--bp-surface); border: 2px solid var(--bp-outline-variant); color: var(--bp-action); }
 .aw-stream__icon .bp-symbol { inline-size: 12px; block-size: 12px; }
 .aw-stream__body { flex: 1 1 280px; display: flex; flex-direction: column; gap: 4px; min-inline-size: 0; }
@@ -492,10 +492,10 @@
 .aw-tile[aria-pressed="true"] { box-shadow: inset 0 0 0 2px var(--bp-accent); }
 .aw-tile__index { color: var(--bp-accent); font-size: 12px; }
-.aw-tile__name { font: 600 18px/24px var(--bp-font-sans); }
+.aw-tile__name { font: 600 18px/24px var(--bp-font-display); }
 .aw-tile__count { font-size: 12px; opacity: 0.85; }
 .aw-toolbar { display: flex; flex-wrap: wrap; align-items: center; gap: 12px; padding: 14px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-surface); }
 .aw-toolbar__chips { flex-basis: 100%; padding-block-start: 12px; border-block-start: 1px solid var(--bp-outline-variant); }
 .aw-material { overflow: hidden; }
-.aw-material__plate { display: flex; align-items: flex-end; justify-content: space-between; block-size: 104px; padding: 14px 16px; background: linear-gradient(135deg, var(--bp-primary), var(--bp-primary)); color: var(--bp-accent); }
+.aw-material__plate { display: flex; align-items: flex-end; justify-content: space-between; block-size: 104px; padding: 14px 16px; background: linear-gradient(135deg, var(--bp-primary), var(--bp-secondary)); color: var(--bp-accent); }
 .aw-material__plate .aw-mono { padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-overlay-strong); color: #fff; }
 .aw-material__body { display: flex; flex-direction: column; gap: 8px; padding: 0 18px; flex: 1; }
@@ -513,6 +513,6 @@
 .aw-stat-panel { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); margin: 0; border-radius: var(--bp-radius-lg); overflow: hidden; background: var(--bp-primary); color: var(--bp-on-primary); }
 .aw-stat-panel > div { display: flex; flex-direction: column; justify-content: flex-end; gap: 6px; padding: 20px 18px; }
-.aw-stat-panel > div + div { border-inline-start: 1px solid var(--bp-primary); }
-.aw-stat-panel dt { font: 700 11px/14px var(--bp-font-sans); letter-spacing: 0.4px; text-transform: uppercase; color: var(--bp-on-brand-subtle); }
+.aw-stat-panel > div + div { border-inline-start: 1px solid var(--bp-secondary); }
+.aw-stat-panel dt { font: 700 11px/14px var(--bp-font-sans); letter-spacing: 0.4px; text-transform: uppercase; color: var(--bp-on-brand-muted); }
 .aw-stat-panel dd { margin: 0; font-size: 24px; color: var(--bp-accent); }
 .aw-legend { display: flex; flex-wrap: wrap; gap: 14px; font-size: 12px; color: var(--bp-muted); }
@@ -539,6 +539,6 @@
 /* Drawer & dialog */
 .aw-drawer { position: fixed; inset: 0; inline-size: 100%; max-inline-size: none; block-size: 100%; max-block-size: none; margin: 0; padding: 0; border: 0; background: transparent; }
-.aw-drawer::backdrop, .aw-dialog::backdrop { background: var(--bp-overlay-soft); }
-.aw-drawer__panel { position: absolute; inset-block: 0; inset-inline-end: 0; display: flex; flex-direction: column; inline-size: min(480px, 100%); background: var(--bp-surface); border-inline-start: 1px solid var(--bp-outline-variant); box-shadow: var(--bp-shadow);
+.aw-drawer::backdrop, .aw-dialog::backdrop { background: var(--bp-scrim); }
+.aw-drawer__panel { position: absolute; inset-block: 0; inset-inline-end: 0; display: flex; flex-direction: column; inline-size: min(480px, 100%); background: var(--bp-surface); border-inline-start: 1px solid var(--bp-outline-variant); box-shadow: var(--bp-shadow-overlay);
   animation: aw-drawer-in var(--bp-duration-enter) var(--bp-ease-enter); }
 .aw-drawer--wide .aw-drawer__panel { inline-size: min(560px, 100%); }
@@ -547,8 +547,8 @@
 @keyframes aw-drawer-in-rtl { from { transform: translateX(-24px); opacity: 0.6; } }
 .aw-drawer__header { display: flex; align-items: flex-start; justify-content: space-between; gap: 12px; padding: 22px 24px; border-block-end: 1px solid var(--bp-outline-variant); }
-.aw-drawer__header--dark { background: var(--bp-primary); color: var(--bp-on-primary); border-color: var(--bp-primary); }
+.aw-drawer__header--dark { background: var(--bp-primary); color: var(--bp-on-primary); border-color: var(--bp-secondary); }
 .aw-drawer__header--dark h2 { color: #fff !important; }
 .aw-drawer__header--dark .aw-drawer__kicker, .aw-drawer__header--dark .aw-shortid { color: var(--bp-accent); }
-.aw-drawer__header--dark .aw-icon-btn { background: var(--bp-primary); border-color: var(--bp-primary); color: #fff; }
+.aw-drawer__header--dark .aw-icon-btn { background: var(--bp-secondary); border-color: var(--bp-secondary); color: #fff; }
 .aw-drawer__heading { display: flex; flex-direction: column; gap: 4px; min-inline-size: 0; }
 .aw-drawer__heading h2 { font-size: 22px; line-height: 28px; overflow-wrap: anywhere; }
@@ -557,5 +557,5 @@
 .aw-drawer__body p { margin: 0; }
 .aw-drawer__footer { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 10px; padding: 16px 24px; border-block-start: 1px solid var(--bp-outline-variant); background: var(--bp-surface-subtle); }
-.aw-dialog { inline-size: min(460px, calc(100% - 32px)); padding: 24px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-surface); color: var(--bp-text); box-shadow: var(--bp-shadow); }
+.aw-dialog { inline-size: min(460px, calc(100% - 32px)); padding: 24px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-lg); background: var(--bp-surface); color: var(--bp-text); box-shadow: var(--bp-shadow-overlay); }
 .aw-dialog h2 { font-size: 20px; line-height: 26px; margin-block-end: 10px; }
 .aw-dialog--danger h2 { color: var(--bp-danger); }
````

## web/src/features/procurement-workspace/procurement-workspace.css

````diff
---
+++
@@ -4,7 +4,7 @@
 /* Images and fallbacks */
 .pcw-image { display: block; inline-size: 100%; block-size: 100%; object-fit: cover; }
-.pcw-plate { display: grid; place-content: center; justify-items: center; gap: 8px; inline-size: 100%; block-size: 100%; min-block-size: 120px; padding: 16px; background: linear-gradient(135deg, var(--bp-primary) 0%, var(--bp-primary) 100%); color: var(--bp-accent); text-align: center; }
+.pcw-plate { display: grid; place-content: center; justify-items: center; gap: 8px; inline-size: 100%; block-size: 100%; min-block-size: 120px; padding: 16px; background: linear-gradient(135deg, var(--bp-primary) 0%, var(--bp-secondary) 100%); color: var(--bp-accent); text-align: center; }
 .pcw-plate__label { max-inline-size: 18ch; color: var(--bp-on-primary); font: 600 12px/16px var(--bp-font-mono); letter-spacing: .4px; text-transform: uppercase; }
-.pcw-illustrative { display: inline-flex; align-items: center; padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-overlay-strong); color: var(--bp-on-brand-subtle); font: 500 11px/16px var(--bp-font-mono); letter-spacing: .3px; }
+.pcw-illustrative { display: inline-flex; align-items: center; padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-overlay-strong); color: var(--bp-on-brand-muted); font: 500 11px/16px var(--bp-font-mono); letter-spacing: .3px; }

 /* Hero */
@@ -15,6 +15,6 @@
 .pcw-hero__media::after { content: ''; position: absolute; inset: 0; background: linear-gradient(180deg, transparent 35%, rgba(19, 44, 40, .82) 100%); pointer-events: none; }
 .pcw-hero__caption { position: absolute; z-index: 1; inset-inline: 18px; inset-block-end: 18px; display: flex; flex-direction: column; align-items: flex-start; gap: 8px; color: var(--bp-on-primary); }
-.pcw-hero__caption strong { font: 600 20px/26px var(--bp-font-sans); }
-.pcw-on-dark { color: var(--bp-on-brand-subtle); }
+.pcw-hero__caption strong { font: 600 20px/26px var(--bp-font-display); }
+.pcw-on-dark { color: var(--bp-on-brand-muted); }

 /* Server totals */
@@ -121,7 +121,7 @@
 .pcw-summary dl { display: grid; gap: 10px; margin: 0; }
 .pcw-summary dl > div { display: flex; justify-content: space-between; gap: 12px; padding-block-end: 8px; border-block-end: 1px solid rgba(255, 255, 255, .14); }
-.pcw-summary dt { color: var(--bp-on-brand-subtle); font-size: 13px; }
+.pcw-summary dt { color: var(--bp-on-brand-muted); font-size: 13px; }
 .pcw-summary dd { margin: 0; font-family: var(--bp-font-mono); font-weight: 600; text-align: end; }
-.pcw-summary .aw-muted { color: var(--bp-on-brand-subtle); }
+.pcw-summary .aw-muted { color: var(--bp-on-brand-muted); }
 .pcw-summary__total { font: 600 26px/32px var(--bp-font-mono); color: var(--bp-accent); }
 .pcw-layout { display: grid; grid-template-columns: minmax(0, 8fr) minmax(280px, 4fr); gap: 20px; align-items: start; }
````

## web/src/features/site-engineer-workspace/site-workspace.css

````diff
---
+++
@@ -4,8 +4,8 @@
 .sw-visual { display: block; inline-size: 100%; block-size: 100%; object-fit: cover; }
 .sw-plate { display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 8px; inline-size: 100%; block-size: 100%; min-block-size: 96px;
-  background: linear-gradient(135deg, var(--bp-primary), var(--bp-primary)); color: var(--bp-accent); text-align: center; padding: 12px; }
-.sw-plate__label { font: 500 11px/16px var(--bp-font-mono); color: var(--bp-on-brand-subtle); text-transform: uppercase; letter-spacing: 0.4px; }
-.sw-tag { display: inline-flex; align-self: flex-start; padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-overlay-strong); color: var(--bp-on-brand-subtle); font: 500 11px/16px var(--bp-font-mono); }
-.sw-on-dark { color: var(--bp-on-brand-subtle); }
+  background: linear-gradient(135deg, var(--bp-primary), var(--bp-secondary)); color: var(--bp-accent); text-align: center; padding: 12px; }
+.sw-plate__label { font: 500 11px/16px var(--bp-font-mono); color: var(--bp-on-brand-muted); text-transform: uppercase; letter-spacing: 0.4px; }
+.sw-tag { display: inline-flex; align-self: flex-start; padding: 2px 8px; border-radius: var(--bp-radius-sm); background: var(--bp-overlay-strong); color: var(--bp-on-brand-muted); font: 500 11px/16px var(--bp-font-mono); }
+.sw-on-dark { color: var(--bp-on-brand-muted); }

 /* Hero layouts */
@@ -16,5 +16,5 @@
 .sw-hero__caption, .sw-media-card figcaption { position: absolute; inset-inline: 0; inset-block-end: 0; display: flex; flex-direction: column; gap: 8px; padding: 20px 22px;
   background: linear-gradient(to top, var(--bp-primary) 10%, rgb(19 44 40 / 0.7) 65%, transparent); color: #fff; }
-.sw-hero__caption strong, .sw-media-card strong { font: 600 18px/24px var(--bp-font-sans); color: #fff; }
+.sw-hero__caption strong, .sw-media-card strong { font: 600 18px/24px var(--bp-font-display); color: #fff; }
 .sw-hero__caption .aw-btn { align-self: flex-start; }
 .sw-split-hero { display: grid; grid-template-columns: minmax(0, 2fr) minmax(0, 1fr); gap: 24px; align-items: stretch; }
@@ -24,5 +24,5 @@
 .sw-stat-row dt { font: 700 11px/14px var(--bp-font-sans); letter-spacing: 0.4px; text-transform: uppercase; color: var(--bp-muted); }
 .sw-stat-row dd { margin: 4px 0 0; font-size: 26px; line-height: 30px; color: var(--bp-text); }
-.sw-stat--alert { border-color: var(--bp-danger) !important; background: var(--bp-error-container) !important; }
+.sw-stat--alert { border-color: var(--bp-error-border) !important; background: var(--bp-error-container) !important; }
 .sw-stat--alert dd { color: var(--bp-danger); }

@@ -60,5 +60,5 @@
 .sw-focus__card:hover { border-color: var(--bp-primary); }
 .sw-focus__line { display: flex; flex-wrap: wrap; gap: 6px; }
-.sw-focus__go { display: inline-flex; align-items: center; gap: 4px; margin-block-start: auto; font-size: 12px; font-weight: 700; color: var(--bp-primary); }
+.sw-focus__go { display: inline-flex; align-items: center; gap: 4px; margin-block-start: auto; font-size: 12px; font-weight: 700; color: var(--bp-action); }
 .sw-task--actionable { box-shadow: inset 0 0 0 1px var(--bp-accent); }
 .sw-raise { position: relative; z-index: 2; }
@@ -66,5 +66,5 @@
 .sw-lifecycle { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; margin: 4px 0 0; padding: 0; list-style: none; }
 .sw-lifecycle li { display: flex; align-items: center; gap: 8px; padding: 10px 12px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); background: var(--bp-canvas); font-size: 13px; font-weight: 600; color: var(--bp-muted); }
-.sw-lifecycle li.is-done { background: var(--bp-success-container); border-color: var(--bp-success); color: var(--bp-on-success-container); }
+.sw-lifecycle li.is-done { background: var(--bp-success-container); border-color: var(--bp-success-border); color: var(--bp-on-success-container); }
 .sw-lifecycle li.is-current { background: var(--bp-primary); border-color: var(--bp-primary); color: #fff; box-shadow: inset 0 -3px 0 var(--bp-accent); }
 .sw-lifecycle__dot { display: grid; place-items: center; inline-size: 24px; block-size: 24px; border-radius: 50%; background: var(--bp-surface); color: var(--bp-text); font: 600 12px/1 var(--bp-font-mono); flex: none; }
@@ -81,5 +81,5 @@
 .sw-material-card__foot { margin: 14px 18px 16px; }
 .sw-qty { margin: 0; font-size: 22px; }
-.sw-qty .aw-mono { font-size: 22px; color: var(--bp-primary); }
+.sw-qty .aw-mono { font-size: 22px; color: var(--bp-action); }
 .sw-picker { display: flex; flex-direction: column; gap: 8px; }
 .sw-picker__option { display: flex; align-items: center; gap: 12px; inline-size: 100%; padding: 8px; border: 1px solid var(--bp-outline-variant); border-radius: var(--bp-radius-md); background: var(--bp-surface); font: inherit; color: inherit; text-align: start; cursor: pointer; }
@@ -165,5 +165,5 @@
 .sw-review__list { display: flex; flex-direction: column; gap: 6px; margin: 0; }
 .sw-review__list div { display: flex; justify-content: space-between; gap: 10px; padding: 6px 0; border-block-end: 1px solid var(--bp-outline-variant); font-size: 13px; }
-.sw-review__list dt { font-family: inherit; color: var(--bp-muted); }
+.sw-review__list dt { font-family: var(--bp-font-sans); color: var(--bp-muted); }
 .sw-review__list dd { margin: 0; font-weight: 600; }
 .sw-review--warn dd { color: var(--bp-warning); }
````
