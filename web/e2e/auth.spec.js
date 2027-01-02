import { test, expect } from '@playwright/test'

// Synthetic browser-contract fixtures only. Runtime authentication has no fake-login mode.
const imageUser = '11111111-2222-3333-4444-555555555555'
const avatarPath = `/api/v1/images/avatars/${imageUser}`
const avatarPng = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jPioAAAAASUVORK5CYII=', 'base64')

async function fixture(page, { signedIn = false, loginStatus = 200, meStatus = 200, logoutOffline = false, avatar = false } = {}) {
  let authenticated = signedIn
  let image = null
  let revision = 0
  const requests = []
  const current = () => ({ user: { id: avatar ? imageUser : 'fixture-user', fullName: 'Fixture User', organizationId: 'fixture-org', roles: ['MANAGER', 'SITE_ENGINEER'] }, session: { idleExpiresAtUtc: new Date(Date.now() + 1800000).toISOString(), absoluteExpiresAtUtc: new Date(Date.now() + 28800000).toISOString() } })
  await page.route('https://buildpro.test/**', async route => {
    const request = route.request(); const url = new URL(request.url())
    if (!url.pathname.startsWith('/api/')) {
      const response = await fetch(`http://127.0.0.1:5181${url.pathname}${url.search}`)
      return route.fulfill({ status: response.status, headers: { 'Content-Type': response.headers.get('Content-Type') || 'text/plain' }, body: Buffer.from(await response.arrayBuffer()) })
    }
    const media = url.pathname === avatarPath
    requests.push({ path: url.pathname, method: request.method(), headers: request.headers(), body: media ? request.postDataBuffer() : request.postDataJSON() })
    const json = (body, status = 200, headers = {}) => route.fulfill({ status, contentType: 'application/json', headers: { 'Cache-Control': 'no-store', ...headers }, body: JSON.stringify(body) })
    if (avatar && authenticated && (media || url.pathname === `${avatarPath}/status`)) {
      const status = () => ({ hasImage: image !== null, canWrite: true, revision: image ? `"fixture-${revision}"` : '"none"' })
      if (!media) return json(status())
      if (request.method() === 'GET') return image
        ? route.fulfill({ status: 200, contentType: 'image/png', body: image })
        : json({}, 404)
      if (request.headers()['if-match'] !== status().revision) return json({ code: 'IMAGE_CHANGED' }, 412)
      if (request.headers()['x-csrf-token'] !== 'bound-fixture') return json({}, 400)
      image = request.method() === 'PUT' ? request.postDataBuffer() : null
      revision++
      return json(status())
    }
    if (url.pathname.endsWith('/csrf')) return json({ requestToken: authenticated ? 'bound-fixture' : 'anonymous-fixture' })
    if (url.pathname.endsWith('/login')) {
      if (loginStatus !== 200) return json({ code: loginStatus === 401 ? 'AUTH_INVALID_CREDENTIALS' : 'AUTH_RATE_LIMITED' }, loginStatus, { 'Retry-After': '2' })
      authenticated = true; return json(current(), 200, { 'Set-Cookie': '__Host-buildpro-session=synthetic-browser-fixture; Secure; HttpOnly; SameSite=Lax; Path=/' })
    }
    if (url.pathname.endsWith('/logout')) {
      if (logoutOffline) return route.abort('internetdisconnected')
      authenticated = false; return route.fulfill({ status: 204, headers: { 'Set-Cookie': '__Host-buildpro-session=; Secure; HttpOnly; SameSite=Lax; Path=/; Max-Age=0' } })
    }
    if (url.pathname.endsWith('/me')) return authenticated && meStatus === 200 ? json(current()) : json({ code: meStatus === 503 ? 'AUTH_UNAVAILABLE' : 'AUTH_REQUIRED' }, meStatus === 503 ? 503 : 401)
    return json({}, 404)
  })
  return requests
}

test('avatar previews locally, appears after upload, can be replaced and removed', async ({ page }) => {
  const requests = await fixture(page, { signedIn: true, avatar: true })
  await page.goto('/')
  await expect(page.getByRole('button', { name: 'Choose image' })).toBeVisible()
  const choose = () => page.locator('input[type=file]').setInputFiles({ name: 'avatar.png', mimeType: 'image/png', buffer: avatarPng })
  await choose()
  await expect(page.getByRole('img', { name: 'Image preview' })).toBeVisible()
  expect(requests.some(request => request.method === 'PUT')).toBe(false)
  await page.getByRole('button', { name: 'Save image' }).click()
  await expect(page.getByRole('img', { name: 'Profile image' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Choose replacement' })).toBeVisible()
  await choose()
  await page.getByRole('button', { name: 'Save image' }).click()
  await expect(page.getByRole('img', { name: 'Profile image' })).toHaveAttribute('src', /fixture-2/)
  await page.getByRole('button', { name: 'Remove image' }).click()
  await expect(page.getByRole('img', { name: 'Profile image' })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Choose image' })).toBeVisible()
  const changes = requests.filter(request => request.path === avatarPath && ['PUT', 'DELETE'].includes(request.method))
  expect(changes.map(request => request.headers['if-match'])).toEqual(['"none"', '"fixture-1"', '"fixture-2"'])
  expect(changes[0].body).toEqual(avatarPng)
})
async function signIn(page) {
  await page.getByLabel('Email address').fill('fixture@example.test')
  await page.getByLabel('Password', { exact: true }).fill('fixture-only')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
}

for (const width of [320, 390, 768, 1024, 1440]) test(`login, restore and logout at ${width}px`, async ({ page }) => {
  await page.setViewportSize({ width, height: 900 }); const requests = await fixture(page)
  await page.goto('/'); await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(page.getByText('Enter a valid email address (up to 254 characters).')).toBeVisible()
  await expect(page.getByLabel('Email address')).toBeFocused()
  await signIn(page); await expect(page.getByRole('heading', { name: 'Welcome, Fixture User' })).toBeVisible()
  await expect(page.getByRole('list', { name: 'Assigned roles' }).getByText('Manager', { exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  expect(await page.evaluate(() => document.cookie.includes('__Host-buildpro-session'))).toBe(false)
  expect(await page.evaluate(() => Object.keys(localStorage).filter(key => key !== 'buildpro.logoutPending'))).toEqual([])
  await page.reload(); await expect(page.getByRole('heading', { name: 'Welcome, Fixture User' })).toBeVisible()
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  // Private content hides immediately; await revocation before navigating away.
  await expect(page.getByRole('button', { name: 'Retry sign-out' })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Sign in', exact: true })).toBeEnabled()
  await page.goBack(); await expect(page.getByRole('heading', { name: 'Welcome, Fixture User' })).toHaveCount(0)
  const login = requests.find(x => x.path.endsWith('/login')); expect(login.headers['x-csrf-token']).toBe('anonymous-fixture')
  const logout = requests.find(x => x.path.endsWith('/logout')); expect(logout.headers['x-csrf-token']).toBe('bound-fixture')
  expect(requests.some(x => x.headers.authorization || x.path.includes('mobile'))).toBe(false)
})

test('keyboard fields, show-password control and invalid credentials remain accessible', async ({ page }) => {
  await fixture(page, { loginStatus: 401 }); await page.goto('/login')
  await page.getByLabel('Email address').focus(); await page.keyboard.type('fixture@example.test'); await page.keyboard.press('Tab')
  await expect(page.getByLabel('Password', { exact: true })).toBeFocused(); await page.keyboard.type('fixture-only')
  await page.getByRole('button', { name: 'Show password' }).click(); await expect(page.getByLabel('Password', { exact: true })).toHaveAttribute('type', 'text')
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('email or password is incorrect')
  await expect(page.getByLabel('Email address')).toHaveValue('fixture@example.test')
  await expect(page.getByRole('alert')).toBeFocused()
})

test('429 prevents immediate resubmission and 503 restoration hides private content', async ({ page }) => {
  await fixture(page, { loginStatus: 429 }); await page.goto('/login'); await signIn(page)
  await expect(page.getByRole('button', { name: /Try again in/ })).toBeDisabled()
  await page.unrouteAll({ behavior: 'wait' }); await fixture(page, { signedIn: true, meStatus: 503 }); await page.reload()
  await expect(page.getByRole('heading', { name: 'We couldn’t confirm your session' })).toBeVisible()
  await expect(page.getByText('Your saved session has been kept. Try again when you’re connected.')).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Welcome, Fixture User' })).toHaveCount(0)
})

test('offline logout blocks private view and automatic restoration after refresh', async ({ page }) => {
  await fixture(page, { signedIn: true, logoutOffline: true }); await page.goto('/')
  await expect(page.getByRole('button', { name: 'Sign out', exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('Sign-out is not yet confirmed')
  await page.reload(); await expect(page.getByRole('heading', { name: 'Welcome, Fixture User' })).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Retry sign-out' })).toBeVisible()
})

for (const [status, message] of [[400, 'request could not be accepted'], [403, 'do not have permission'], [503, 'temporarily unavailable']]) test(`safe rendered login failure for ${status}`, async ({ page }) => {
  await fixture(page, { loginStatus: status }); await page.goto('/login'); await signIn(page)
  await expect(page.getByRole('alert')).toContainText(message)
  await expect(page.getByRole('heading', { name: 'Welcome, Fixture User' })).toHaveCount(0)
})


test('confirmed logout reaches another tab without storage feedback or stale warnings', async ({ page, context }) => {
  await fixture(page, { signedIn: true }); await page.goto('/')
  const other = await context.newPage(); await fixture(other, { signedIn: true }); await other.goto('/')
  await expect(other.getByRole('heading', { name: 'Welcome, Fixture User' })).toBeVisible()
  await page.getByRole('button', { name: 'Sign out', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await expect(other.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await expect(other.getByRole('button', { name: 'Retry sign-out' })).toHaveCount(0)
  expect(await other.evaluate(() => localStorage.getItem('buildpro.logoutPending'))).toBeNull()
})


test('first visit has one main heading, normal login and no expiry alert', async ({ page }) => {
  await fixture(page); await page.goto('/login')
  await expect(page.getByRole('heading', { level: 1, name: 'Sign in to your workspace' })).toBeVisible()
  await expect(page.getByRole('alert')).toHaveCount(0)
  await expect(page.getByRole('form', { name: 'Sign in to your workspace' })).toBeVisible()
  await expect(page.locator('.auth-brand-panel__scrim')).toHaveAttribute('aria-hidden', 'true')
})

test('validation is associated with fields and clears as the user corrects them', async ({ page }) => {
  await fixture(page); await page.goto('/login')
  const email = page.getByLabel('Email address'); const password = page.getByLabel('Password', { exact: true })
  await page.getByRole('button', { name: 'Sign in', exact: true }).click()
  await expect(email).toBeFocused(); await expect(email).toHaveAttribute('aria-describedby', 'email-error')
  await expect(email).toHaveAttribute('aria-invalid', 'true')
  await email.fill('fixture@example.test'); await expect(email).toHaveAttribute('aria-invalid', 'false')
  await expect(page.locator('#email-error')).toHaveCount(0)
  await email.press('Tab'); await expect(password).toBeFocused()
  await expect(password).toHaveAttribute('aria-describedby', 'password-error')
  await password.fill('fixture-only'); await expect(page.locator('#password-error')).toHaveCount(0)
  await password.press('Tab'); const toggle = page.getByRole('button', { name: 'Show password' })
  await expect(toggle).toBeFocused(); await expect(toggle).toHaveAttribute('aria-controls', 'login-password')
  await toggle.press('Space'); await expect(password).toHaveAttribute('type', 'text')
  await expect(page.getByRole('button', { name: 'Hide password' })).toHaveAttribute('aria-pressed', 'true')
  await page.getByRole('button', { name: 'Hide password' }).press('Space')
  await expect(password).toHaveAttribute('type', 'password')
})

test('401 after confirmed login still reports expiry and removes the private view', async ({ page }) => {
  await fixture(page); await page.goto('/login'); await signIn(page)
  await expect(page.getByRole('heading', { name: 'Welcome, Fixture User' })).toBeVisible()
  await page.route('https://buildpro.test/api/v1/me', route => route.fulfill({ status: 401, contentType: 'application/json', body: JSON.stringify({ code: 'AUTH_REQUIRED' }) }))
  await page.getByRole('button', { name: 'Check session' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await expect(page.getByRole('alert')).toContainText('Your session has ended')
  await expect(page.getByRole('alert')).toBeFocused()
  await expect(page.getByRole('heading', { name: 'Welcome, Fixture User' })).toHaveCount(0)
})

test('a confirmed session still expires after a transient validation outage', async ({ page }) => {
  await fixture(page, { signedIn: true }); await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Welcome, Fixture User' })).toBeVisible()
  await page.route('https://buildpro.test/api/v1/me', route => route.fulfill({ status: 503, contentType: 'application/json', body: '{}' }))
  await page.getByRole('button', { name: 'Check session' }).click()
  await expect(page.getByRole('heading', { name: 'We couldn’t confirm your session' })).toBeVisible()
  await page.route('https://buildpro.test/api/v1/me', route => route.fulfill({ status: 401, contentType: 'application/json', body: JSON.stringify({ code: 'AUTH_REQUIRED' }) }))
  await page.getByRole('button', { name: 'Try again', exact: true }).click()
  await expect(page.getByRole('alert')).toContainText('Your session has ended')
})

test('inset password control stays usable at 320px with enlarged text', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 900 }); await fixture(page); await page.goto('/login')
  await expect(page.getByRole('heading', { name: 'Sign in to your workspace' })).toBeVisible()
  await page.addStyleTag({ content: 'html { font-size: 200%; }' })
  const input = await page.getByLabel('Password', { exact: true }).boundingBox()
  const toggle = await page.getByRole('button', { name: 'Show password' }).boundingBox()
  expect(toggle.x).toBeGreaterThan(input.x); expect(toggle.x + toggle.width).toBeLessThan(input.x + input.width)
  expect(toggle.y).toBeGreaterThan(input.y); expect(toggle.y + toggle.height).toBeLessThan(input.y + input.height)
  expect(toggle.height).toBeGreaterThanOrEqual(44)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  await page.getByRole('button', { name: 'Show password' }).click()
  await expect(page.getByLabel('Password', { exact: true })).toHaveAttribute('type', 'text')
})
