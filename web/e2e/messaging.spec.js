import { test, expect } from '@playwright/test'
import { fixtureId, projectsFixture } from './project-fixture.js'

const [rfq, thread, supplier, secondSupplier, otherSupplier, message, older] =
  Array.from({ length: 7 }, (_, i) => fixtureId(920 + i))
const route = '/messages/' + thread
const creation = '/messages/new/RFQ/' + rfq
const history = '/conversations/' + thread
const directory = '/conversation-contexts/RFQ/' + rfq + '/recipients'
const date = '2026-11-28T16:00:00Z'
const context = { contextType: 'RFQ', resourceId: rfq, title: 'Harbor expansion' }
const partner = { userId: supplier, fullName: 'Atlas Supplier', organizationName: 'Atlas', supplierOrganizationId: otherSupplier }
const competitor = { userId: secondSupplier, fullName: 'Coast Supplier', organizationName: 'Coast', supplierOrganizationId: secondSupplier }
const conversation = { conversationId: thread, createdAt: date, context, participants: [
  { userId: fixtureId(15), fullName: 'Procurement' }, { userId: supplier, fullName: partner.fullName },
] }
const literal = '<b data-literal="memo">Shared plan</b>'

async function setup(page, role) {
  const state = await projectsFixture(page, { roles: [role] })
  const progress = { revoked: false, created: role === 'SUPPLIER', sent: role === 'SUPPLIER', attemptedKey: null }
  const seen = { messageId: message, senderUserId: fixtureId(15), senderName: 'Procurement', content: literal, sentAt: date }
  function pager(data) { return { data, page: { number: 1, size: 25, totalItems: data.length, totalPages: data.length ? 1 : 0 } } }
  state.before = async args => (await dispatch(args)) !== false
  function dispatch({ route, url, method, body, json, error }) {
    const path = url.pathname.slice('/api/v1'.length)
    if (path === directory) return role === 'SUPPLIER'
      ? error(403, 'ACCESS_DENIED') : json({ context, ...pager([partner, competitor]) })
    if (path === '/conversations') {
      if (method === 'GET') return json(pager(progress.created && !progress.revoked ? [conversation] : []))
      if (route.request().headers()['x-csrf-token'] !== 'synthetic-bound-csrf') return error(400, 'AUTH_CSRF_INVALID')
      expect(body).toEqual({ contextType: 'RFQ', resourceId: rfq, participantIds: [supplier] })
      progress.created = true
      return json(conversation, 201)
    }
    if (path === history) {
      if (progress.revoked) return error(404, 'RESOURCE_NOT_FOUND')
      if (url.searchParams.get('beforeMessageId') === message)
        return json({ conversation, messages: [{ ...seen, messageId: older, content: 'Previous note' }], beforeMessageId: null })
      return json({ conversation, messages: progress.sent ? [seen] : [], beforeMessageId: progress.sent ? message : null })
    }
    if (path === history + '/messages' && method === 'POST') {
      if (progress.revoked) return error(404, 'RESOURCE_NOT_FOUND')
      if (route.request().headers()['x-csrf-token'] !== 'synthetic-bound-csrf') return error(400, 'AUTH_CSRF_INVALID')
      expect(body).toEqual({ content: literal, clientMessageId: expect.stringMatching(/^[0-9a-f-]{36}$/) })
      if (!progress.attemptedKey) {
        progress.attemptedKey = body.clientMessageId
        return error(503, 'MESSAGING_UNAVAILABLE')
      }
      expect(body.clientMessageId).toBe(progress.attemptedKey)
      progress.sent = true
      return json(seen)
    }
    return false
  }
  return { state, progress }
}

test('Procurement selects one supplier and sends safely rendered plain text', async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 850 })
  const { state } = await setup(page, 'PROCUREMENT_OFFICER')
  await page.goto(creation)
  await page.getByRole('checkbox', { name: /Atlas Supplier/ }).check()
  await expect(page.getByRole('checkbox', { name: /Coast Supplier/ })).toBeDisabled()
  await page.getByRole('button', { name: 'Create conversation' }).click()
  await expect(page).toHaveURL(new RegExp(route + '$'))
  await page.getByLabel('Message', { exact: true }).fill(literal)
  await page.getByRole('button', { name: 'Send message' }).click()
  await expect(page.getByRole('alert')).toContainText('The result could not be confirmed')
  await page.getByRole('button', { name: 'Send message' }).click()
  await expect(page.getByText(literal, { exact: true })).toBeVisible()
  await expect(page.locator('b[data-literal]')).toHaveCount(0)
  await page.getByRole('button', { name: 'Older messages' }).click()
  await expect(page.getByText('Previous note', { exact: true })).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)).toBe(true)
  expect(state.calls.filter(call => call.method === 'POST').map(call => call.csrf))
    .toEqual(['synthetic-bound-csrf', 'synthetic-bound-csrf', 'synthetic-bound-csrf'])
})

test('Supplier refresh removes history and write controls after revocation', async ({ page }) => {
  const { state, progress } = await setup(page, 'SUPPLIER')
  await page.goto('/messages')
  await page.getByRole('link', { name: /Harbor expansion/ }).click()
  await expect(page.getByText(literal, { exact: true })).toBeVisible()
  await page.getByLabel('Message', { exact: true }).fill('Private draft')
  progress.revoked = true
  await page.getByRole('button', { name: 'Refresh messages' }).click()
  await expect(page.getByRole('alert')).toContainText('unavailable to your account')
  await expect(page.getByText(literal, { exact: true })).toHaveCount(0)
  await expect(page.getByLabel('Message', { exact: true })).toHaveCount(0)
  await page.goto(creation)
  await expect(page.getByRole('heading', { name: 'Messaging access unavailable' })).toBeVisible()
  expect(state.calls.filter(call => call.path.includes('/recipients'))).toHaveLength(0)
})
