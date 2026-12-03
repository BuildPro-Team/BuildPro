import { projectIdPattern } from '../project-management/projectValidation.js'

export const contextNames = { PROJECT: 'Project', RFQ: 'RFQ', PO: 'Purchase order', DELIVERY: 'Delivery' }
export const canStartConversation = user => Boolean(user?.organizationId &&
  user.roles?.some(role => ['MANAGER', 'PROCUREMENT_OFFICER', 'SITE_ENGINEER'].includes(role)))
export const canReadMessages = user => canStartConversation(user) || Boolean(user?.organizationId && user.roles?.includes('SUPPLIER'))

export function validMessage(value) {
  // Match .NET's supported control characters while keeping tabs and line breaks.
  return value.length <= 2000 && Boolean(value.trim()) && ![...value].some(character => {
    const code = character.charCodeAt(0)
    return (code < 32 && !['\n', '\r', '\t'].includes(character)) || code >= 127 && code <= 159
  })
}

function failed(status, code) {
  const messages = {
    MESSAGING_VALIDATION_FAILED: 'Check the selected participants or message text before trying again.',
    MESSAGE_ID_CONFLICT: 'This send was already used for another message. Edit the draft and try again.',
    AUTH_CSRF_INVALID: 'The security check expired. Review your input and try again.',
  }
  return Object.assign(new Error(messages[code] ?? (
    status === 401 ? 'Your session has ended. Sign in again.'
      : status === 403 || status === 404 ? 'This conversation or resource is unavailable to your account.'
      : 'The result could not be confirmed. Refresh before trying again.'
  )), { status, code })
}

function invalid() { throw failed(503, 'INVALID_RESPONSE') }
function id(value) {
  if (typeof value !== 'string' || !projectIdPattern.test(value)) invalid()
  return value.toLowerCase()
}

function conversation(value) {
  id(value?.conversationId)
  if (!Object.hasOwn(contextNames, value.context?.contextType) || typeof value.context.title !== 'string' ||
    !Array.isArray(value.participants)) invalid()
  id(value.context.resourceId)
  return value
}

export function createMessagingApi(request) {
  async function call(path, options) {
    try { return (await request(path, options)).data }
    catch (error) {
      if (error.name === 'AbortError') throw error
      throw failed(error.status, error.code)
    }
  }
  return {
    async list(page, signal) {
      const result = await call('/conversations?page=' + page, { signal })
      if (!Array.isArray(result?.data) || !result.page) invalid()
      result.data.forEach(conversation)
      return result
    },
    async recipients(type, resourceId, page, signal) {
      if (!Object.hasOwn(contextNames, type)) invalid()
      const result = await call('/conversation-contexts/' + type + '/' + id(resourceId) + '/recipients?page=' + page, { signal })
      if (!Array.isArray(result?.data) || !result.page || result.context?.contextType !== type ||
        result.context?.resourceId !== id(resourceId)) invalid()
      return result
    },
    async create(contextType, resourceId, participantIds, signal) {
      return conversation(await call('/conversations', {
        method: 'POST', body: { contextType, resourceId: id(resourceId), participantIds }, signal,
      }))
    },
    async history(conversationId, before, signal) {
      const result = await call('/conversations/' + id(conversationId) + (before ? '?beforeMessageId=' + id(before) : ''), { signal })
      if (conversation(result?.conversation).conversationId !== id(conversationId) || !Array.isArray(result.messages)) invalid()
      if (result.beforeMessageId != null) id(result.beforeMessageId)
      return result
    },
    async send(conversationId, content, clientMessageId, signal) {
      const result = await call('/conversations/' + id(conversationId) + '/messages', { method: 'POST', body: { content, clientMessageId: id(clientMessageId) }, signal })
      id(result?.messageId)
      return result
    },
  }
}
