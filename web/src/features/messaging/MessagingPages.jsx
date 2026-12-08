import { useCallback, useMemo, useRef, useState } from 'react'
import { followLink, navigate } from '../../app/navigation.js'
import { ProjectFailure, ProjectLoading, ProjectNotice, ProjectPagination } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { canReadMessages, canStartConversation, contextNames, createMessagingApi, validMessage } from './messagingApi.js'
import '../rfq-management/rfq.css'
import './messaging.css'

const time = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })
const link = (href, label) => <a className="project-text-link" href={href} onClick={followLink}>{label}</a>
const contextHeading = value => `${contextNames[value.contextType]} · ${value.title}`
const denied = failure => failure && [401, 403, 404].includes(failure.status)

export function MessagingRoute({ auth, contextType, resourceId, conversationId }) {
  const api = useMemo(() => createMessagingApi(auth.request), [auth.request])
  const { retry } = auth
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const user = auth.current.user
  const canCreate = canStartConversation(user)
  if (!canReadMessages(user) || contextType && !canCreate)
    return <section className="projects-page"><h1>Messaging access unavailable</h1>{link('/', 'Back to account')}</section>
  if (contextType) return <NewConversation key={contextType + resourceId} api={api} contextType={contextType} resourceId={resourceId} onError={onError} />
  if (conversationId) return <MessageThread key={conversationId} api={api} conversationId={conversationId} onError={onError} />
  return <ConversationList api={api} canCreate={canCreate} onError={onError} />
}

function ReadStatus({ read, label }) {
  return <>
    {read.status === 'loading' && <ProjectLoading label={label} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
  </>
}

function ConversationList({ api, canCreate, onError }) {
  const [page, setPage] = useState(1)
  const load = useCallback(signal => api.list(page, signal), [api, page])
  const read = useProjectRead(load, null, onError)
  return <section className="projects-page">
    <header className="project-page-header">
      <h1>Messages</h1>
      <div className="project-actions">
        <button type="button" className="auth-secondary" onClick={read.reload}>Refresh conversations</button>
        {canCreate && link('/projects', 'Start from a Project')}
      </div>
    </header>
    <ReadStatus read={read} label="conversations" />
    {read.data && <>
      {!read.data.data.length && <ProjectNotice>No conversations yet.</ProjectNotice>}
      <ul className="rfq-list">{read.data.data.map(row => <li className="project-panel" key={row.conversationId}>
        {link('/messages/' + row.conversationId, contextHeading(row.context))}
        <p>{row.participants.map(participant => participant.fullName).join(', ')}</p>
      </li>)}</ul>
      <ProjectPagination page={read.data.page} onPage={setPage} label="Conversations" />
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
    {link('/messages', '← All conversations')}
    <h1>New conversation</h1>
    <ReadStatus read={read} label="eligible participants" />
    {read.data && <form className="project-panel rfq-draft" onSubmit={create}>
      <h2>{contextHeading(read.data.context)}</h2>
      <p>Choose up to seven participants. Choose users from a single supplier organization when including a supplier.</p>
      <ProjectNotice error={write.error} />
      {write.error && <button type="button" className="auth-secondary" onClick={() => { setSelected([]); write.clear(); read.reload() }}>Refresh recipients</button>}
      {!!selected.length && <ul className="rfq-list" aria-label="Selected participants">
        {selected.map(user => <li key={user.userId}>
          {user.fullName} · <button type="button" className="auth-secondary" disabled={write.pending}
            onClick={() => remove(user.userId)}>Remove {user.fullName}</button>
        </li>)}
      </ul>}
      {!read.data.data.length && <p>No eligible participants on this page.</p>}
      <fieldset disabled={write.pending}><legend>Eligible participants</legend>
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
      <ProjectPagination page={read.data.page} onPage={setPage} label="Recipients" />
      <button className="auth-primary" disabled={!selected.length || write.pending}>Create conversation</button>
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
    {link('/messages', '← All conversations')}
    <h1>Conversation</h1>
    <ReadStatus read={read} label="message history" />
    {read.data && <>
      <header className="project-page-header">
        <div><h2>{contextHeading(read.data.conversation.context)}</h2>
          <p>Participants · {read.data.conversation.participants.map(user => user.fullName).join(', ')}</p></div>
        <button type="button" className="auth-secondary" disabled={write.pending} onClick={latest}>Refresh messages</button>
      </header>
      {read.data.beforeMessageId && <p><button type="button" className="auth-secondary" disabled={write.pending}
        onClick={() => setBefore(read.data.beforeMessageId)}>Older messages</button></p>}
      {!read.data.messages.length && <ProjectNotice>No messages yet.</ProjectNotice>}
      <ol className="rfq-list message-thread" aria-label="Message history">{[...read.data.messages].reverse().map(message =>
        <li key={message.messageId} className="project-panel">
          <p><strong>{message.senderName}</strong> · <time dateTime={message.sentAt}>{time.format(new Date(message.sentAt))}</time></p>
          <p className="message-text">{message.content}</p>
        </li>)}</ol>
      <form className="project-panel rfq-draft" onSubmit={send}>
        <label className="project-field">Message
          <textarea className="message-compose" rows={3} maxLength={2000} value={draft}
            disabled={write.pending} onChange={event => { if (draft.trim() !== event.target.value.trim()) retryKey.current = null; setDraft(event.target.value); setInvalid(false) }} />
        </label>
        {invalid && <ProjectNotice error={new Error('Enter a message of up to 2,000 characters.')} />}
        <ProjectNotice error={write.error} />
        <button className="auth-primary" disabled={write.pending || !draft.trim()}>Send message</button>
      </form>
    </>}
  </section>
}
