import { useCallback, useMemo, useRef, useState } from 'react'
import { followLink, navigate } from '../../app/navigation.js'
import { ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { canReadMessages, canStartConversation, contextNames, createMessagingApi, validMessage } from './messagingApi.js'
import '../rfq-management/rfq.css'
import './messaging.css'
import { localDateFormat, t } from '../../i18n/i18n.js'
import { Icon } from '../../components/Icon.jsx'
import { EmptyState } from '../../components/EmptyState.jsx'

const time = localDateFormat({ dateStyle: 'medium', timeStyle: 'short' })
const link = (href, label) => <a className="project-text-link" href={href} onClick={followLink}>{label}</a>
const contextHeading = value => `${t(contextNames[value.contextType])} · ${value.title}`
const contextIcons = { PROJECT: 'building', RFQ: 'rfq', PO: 'orders', DELIVERY: 'delivery' }
const denied = failure => failure && [401, 403, 404].includes(failure.status)

export function MessagingRoute({ auth, contextType, resourceId, conversationId }) {
  const api = useMemo(() => createMessagingApi(auth.request), [auth.request])
  const { retry } = auth
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const user = auth.current.user
  const canCreate = canStartConversation(user)
  if (!canReadMessages(user) || contextType && !canCreate)
    return <section className="projects-page"><h1>{t("Messaging access unavailable")}</h1>{link('/', t('Back to account'))}</section>
  if (contextType) return <NewConversation key={contextType + resourceId} api={api} contextType={contextType} resourceId={resourceId} onError={onError} />
  if (conversationId) return <MessageThread key={conversationId} api={api} conversationId={conversationId} onError={onError} />
  return <ConversationList api={api} canCreate={canCreate} onError={onError} />
}

function ReadStatus({ read, label }) {
  return <>
    {read.status === 'loading' && <ProjectLoading label={t(label)} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
  </>
}

function ConversationList({ api, canCreate, onError }) {
  const [page, setPage] = useState(1)
  const load = useCallback(signal => api.list(page, signal), [api, page])
  const read = useProjectRead(load, null, onError)
  return <section className="projects-page">
    <header className="project-page-header">
      <h1>{t("Messages")}</h1>
      <div className="project-actions">
        <button type="button" className="auth-secondary" onClick={read.reload}>{t("Refresh conversations")}</button>
        {canCreate && link('/projects', t('Start from a Project'))}
      </div>
    </header>
    <ReadStatus read={read} label={t("conversations")} />
    {read.data && <>
      {!read.data.data.length && <EmptyState role="status" variant="inbox" title={t("No conversations yet.")} />}
      <ul className="rfq-list">{read.data.data.map(row => <li className="project-panel bp-record" key={row.conversationId}>
        <span className="bp-record__icon" aria-hidden="true"><Icon name={contextIcons[row.context.contextType] ?? 'message'} size={20} /></span>
        {link('/messages/' + row.conversationId, contextHeading(row.context))}
        <p className="bp-meta"><Icon name="users" size={14} /><span>{row.participants.map(participant => participant.fullName).join(', ')}</span></p>
      </li>)}</ul>
      <ProjectPagination page={read.data.page} onPage={setPage} label={t("Conversations")} />
    </>}
  </section>
}

function NewConversation({ api, contextType, resourceId, onError }) {
  const [page, setPage] = useState(1)
  const [selected, setSelected] = useState([])
  const write = useProjectWrite()
  const clearOnDenied = useCallback(error => {
    if (denied(error)) setSelected([])
    onError(error)
  }, [onError])
  const load = useCallback(signal => api.recipients(contextType, resourceId, page, signal), [api, contextType, resourceId, page])
  const read = useProjectRead(load, null, clearOnDenied)
  const supplier = selected.find(user => user.supplierOrganizationId)?.supplierOrganizationId

  async function create(event) {
    event.preventDefault()
    const result = await write.run(signal => api.create(contextType, resourceId, selected.map(user => user.userId), signal))
    if (denied(result.error)) read.fail(result.error)
    if (result.ok) navigate('/messages/' + result.value.conversationId)
  }
  const remove = id => setSelected(users => users.filter(user => user.userId !== id))
  return <section className="projects-page">
    {link('/messages', t('← All conversations'))}
    <h1>{t("New conversation")}</h1>
    <ReadStatus read={read} label={t("eligible participants")} />
    {read.data && <form className="project-panel rfq-draft" onSubmit={create}>
      <h2>{t(contextHeading(read.data.context))}</h2>
      <p>{t("Choose up to seven participants. Choose users from a single supplier organization when including a supplier.")}</p>
      <ProjectNotice error={write.error} />
      {write.error && <button type="button" className="auth-secondary" onClick={() => { setSelected([]); write.clear(); read.reload() }}>{t("Refresh recipients")}</button>}
      {!!selected.length && <ul className="rfq-list" aria-label={t("Selected participants")}>
        {selected.map(user => <li key={user.userId}>
          {user.fullName} · <button type="button" className="auth-secondary" disabled={write.pending}
            onClick={() => remove(user.userId)}>{t("Remove")}{' '}{user.fullName}</button>
        </li>)}
      </ul>}
      {!read.data.data.length && <p>{t("No eligible participants on this page.")}</p>}
      <fieldset disabled={write.pending}><legend>{t("Eligible participants")}</legend>
        {read.data.data.map(user => {
          const checked = selected.some(entry => entry.userId === user.userId)
          const disabled = !checked && (selected.length >= 7 || Boolean(supplier && user.supplierOrganizationId && supplier !== user.supplierOrganizationId))
          return <label key={user.userId} className="rfq-choice">
            <input type="checkbox" checked={checked} disabled={disabled}
              onChange={() => checked ? remove(user.userId) : setSelected(rows => [...rows, user])} />
            <span>{user.fullName}<small>{user.organizationName}</small></span>
          </label>
        })}
      </fieldset>
      <ProjectPagination page={read.data.page} onPage={setPage} label={t("Recipients")} />
      <button className="auth-primary" disabled={!selected.length || write.pending}>{t("Create conversation")}</button>
    </form>}
  </section>
}

function MessageThread({ api, conversationId, onError }) {
  const [before, setBefore] = useState(null)
  const [draft, setDraft] = useState('')
  const retryKey = useRef(null)
  const [invalid, setInvalid] = useState(false)
  const write = useProjectWrite()
  const onReadError = useCallback(error => {
    if (denied(error)) { retryKey.current = null; setDraft('') }
    onError(error)
  }, [onError])
  const load = useCallback(signal => api.history(conversationId, before, signal), [api, conversationId, before])
  const read = useProjectRead(load, null, onReadError)
  function latest() {
    if (before) setBefore(null)
    else read.reload()
  }
  async function send(event) {
    event.preventDefault()
    setInvalid(!validMessage(draft))
    if (!validMessage(draft)) return
    retryKey.current ??= crypto.randomUUID()
    const id = retryKey.current
    const result = await write.run(signal => api.send(conversationId, draft, id, signal))
    if (denied(result.error)) read.fail(result.error)
    if (result.ok) { retryKey.current = null; setDraft(''); latest() }
  }
  return <section className="projects-page">
    {link('/messages', t('← All conversations'))}
    <h1>{t("Conversation")}</h1>
    <ReadStatus read={read} label={t("message history")} />
    {read.data && <>
      <header className="project-page-header">
        <div><h2>{t(contextHeading(read.data.conversation.context))}</h2>
          <p>{t("Participants ·")}{' '}{read.data.conversation.participants.map(user => user.fullName).join(', ')}</p></div>
        <button type="button" className="auth-secondary" disabled={write.pending} onClick={latest}>{t("Refresh messages")}</button>
      </header>
      {read.data.beforeMessageId && <p><button type="button" className="auth-secondary" disabled={write.pending}
        onClick={() => setBefore(read.data.beforeMessageId)}>{t("Older messages")}</button></p>}
      {!read.data.messages.length && <EmptyState role="status" variant="inbox" compact title={t("No messages yet.")} />}
      <ol className="rfq-list message-thread" aria-label={t("Message history")}>{[...read.data.messages].reverse().map(message =>
        <li key={message.messageId} className="project-panel">
          <p><strong>{message.senderName}</strong> · <time dateTime={message.sentAt}>{time.format(new Date(message.sentAt))}</time></p>
          <p className="message-text">{message.content}</p>
        </li>)}</ol>
      <form className="project-panel rfq-draft" onSubmit={send}>
        <label className="project-field">{t("Message")}<textarea className="message-compose" rows={3} maxLength={2000} value={draft}
            disabled={write.pending} onChange={event => { if (draft.trim() !== event.target.value.trim()) retryKey.current = null; setDraft(event.target.value); setInvalid(false) }} />
        </label>
        {invalid && <ProjectNotice error={new Error('Enter a message of up to 2,000 characters.')} />}
        <ProjectNotice error={write.error} />
        <button className="auth-primary" disabled={write.pending || !draft.trim()}>{t("Send message")}</button>
      </form>
    </>}
  </section>
}
