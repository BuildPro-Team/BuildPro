import { useCallback, useId, useMemo, useRef, useState } from 'react'
import { followLink, navigate } from '../../app/navigation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { contextNames, createMessagingApi, validMessage } from '../messaging/messagingApi.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { ArchitecturalImage } from '../../components/ArchitecturalImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { localDateFormat, t } from '../../i18n/i18n.js'
import { Avatar, Chips, Drawer, Empty, Eyebrow, Failure, Instant, LinkButton, Loading, Notice, Pager, Pill } from './ManagerKit.jsx'
import { canSelectRecipient, chronologicalDays, contextOrder, groupConversations, searchConversations } from './managerPresentation.js'

const contextIcon = { PROJECT: 'apartment', RFQ: 'requestQuote', PO: 'receiptLong', DELIVERY: 'localShipping' }
const contextGroup = { PROJECT: 'Projects', RFQ: 'RFQs', PO: 'Purchase Orders', DELIVERY: 'Deliveries' }
const resourcePath = ({ contextType, resourceId }) => ({ PROJECT: '/projects/', RFQ: '/rfqs/', PO: '/purchase-orders/', DELIVERY: '/deliveries/' })[contextType] + resourceId
const denied = error => [401, 403, 404].includes(error?.status)
const timeFormat = localDateFormat({ timeStyle: 'short' })
const dayHeading = localDateFormat({ dateStyle: 'full' })

export function ManagerMessagingRoute({ auth, contextType, resourceId, conversationId }) {
  const api = useMemo(() => createMessagingApi(auth.request), [auth.request])
  const { retry } = auth
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  if (contextType) return <NewConversation key={contextType + resourceId} api={api} contextType={contextType} resourceId={resourceId} user={auth.current.user} onError={onError} />
  if (conversationId) return <ConversationWorkspace key={conversationId} api={api} conversationId={conversationId} user={auth.current.user} onError={onError} />
  return <MessagesInbox api={api} onError={onError} />
}

/** SIGNATURE-01 · Messages Inbox: editorial correspondence directory grouped by resource context. */
function MessagesInbox({ api, onError }) {
  const [page, setPage] = useState(1); const [group, setGroup] = useState('ALL'); const [search, setSearch] = useState('')
  const searchId = useId()
  const read = useProjectRead(useCallback(signal => api.list(page, signal), [api, page]), null, onError)
  usePageTrail([{ label: t('Architectural Correspondence Lounge') }])
  const rows = useMemo(() => read.data?.data ?? [], [read.data])
  const counts = Object.fromEntries(contextOrder.map(type => [type, rows.filter(row => row.context.contextType === type).length]))
  const visible = searchConversations(group === 'ALL' ? rows : rows.filter(row => row.context.contextType === group), search)
  return <div className="aw-page">
    <TopbarActions><button type="button" className="aw-btn aw-btn--secondary aw-btn--topbar" onClick={read.reload} disabled={read.status === 'loading'}>
      <Symbol name="refresh" size={18} /><span>{t('Refresh Conversations')}</span></button></TopbarActions>
    <section className="aw-banner aw-banner--plain" aria-labelledby="inbox-title">
      <div className="aw-banner__text"><Eyebrow>{t('Project & Procurement Correspondence')}</Eyebrow>
        <h1 id="inbox-title" tabIndex={-1}>{t('Messages Inbox')}</h1>
        <p className="aw-lede">{t('Direct operational threads anchored to your authorized Projects, RFQs, purchase orders and deliveries.')}</p></div>
      <div className="aw-banner__tools">
        <Chips label={t('Filter conversations by context')} value={group} onChange={setGroup} options={[
          { value: 'ALL', label: t('All'), count: rows.length },
          ...contextOrder.map(type => ({ value: type, label: t(contextGroup[type]), count: counts[type] })),
        ]} />
        <div className="aw-search"><label className="sr-only" htmlFor={searchId}>{t('Search this page of conversations')}</label><Symbol name="search" size={18} />
          <input id={searchId} type="search" value={search} maxLength={200} placeholder={t('Search title or participant…')} onChange={event => setSearch(event.target.value)} /></div>
      </div>
    </section>
    <div className="aw-split aw-split--8-4">
      <section className="aw-correspondence" aria-label={t('Conversations')}>
        {read.status === 'loading' && <Loading label={t('conversations')} />}
        {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
        {read.status === 'ready' && (visible.length ? groupConversations(visible).map(([type, items]) => <section key={type} className="aw-correspondence__group" aria-labelledby={`group-${type}`}>
          <h2 id={`group-${type}`} className="aw-label">{t(contextGroup[type])}</h2>
          <ul>{items.map(row => <li key={row.conversationId}>
            <a className="aw-letter" href={'/messages/' + row.conversationId} onClick={followLink}>
              <span className="aw-letter__icon" aria-hidden="true"><Symbol name={contextIcon[row.context.contextType]} size={20} /></span>
              <span className="aw-letter__main"><span className="aw-strong aw-block"><bdi>{row.context.title}</bdi></span>
                <span className="aw-muted aw-small aw-block"><bdi>{row.participants.map(person => person.fullName).join(', ')}</bdi></span></span>
              <span className="aw-faces" aria-hidden="true">{row.participants.slice(0, 4).map(person => <Avatar key={person.userId} name={person.fullName} size="xs" />)}</span>
              <span className="aw-mono aw-muted aw-small"><Instant value={row.createdAt} /></span>
              <span className="aw-letter__open">{t('Open')}<Symbol name="arrowForward" size={16} /></span>
            </a></li>)}</ul>
        </section>) : <Empty title={rows.length ? t('No conversations match this view.') : t('No conversations yet.')} message={rows.length ? t('Clear the search or choose another context.') : t('Start a conversation from a Project, RFQ, purchase order or delivery.')} icon="forum" />)}
        {read.data && <>
          <p className="aw-small aw-muted">{t('Filters and search apply to the conversations on this page. Unread markers are not provided for conversations.')}</p>
          <Pager page={read.data.page} onPage={setPage} label={t('Conversation pagination')} /></>}
      </section>
      <aside className="aw-card aw-guide" aria-labelledby="start-title">
        <ArchitecturalImage name="metroHub" decorative sizes="(max-width: 1024px) 100vw, 30vw" className="aw-guide__image" />
        <div className="aw-card--pad">
          <h2 id="start-title">{t('Start a New Conversation')}</h2>
          <p className="aw-muted aw-small">{t('Every BuildPro conversation is anchored to a construction resource, so participant eligibility comes from that resource. Open one, then choose its Message action.')}</p>
          <ul className="aw-guide__links">
            {[['apartment', 'From a Project', '/projects'], ['requestQuote', 'From an RFQ (inside a Project)', '/projects'], ['receiptLong', 'From a purchase order', '/purchase-orders'], ['localShipping', 'From a delivery', '/deliveries']].map(([icon, label, href]) =>
              <li key={label}><a href={href} onClick={followLink}><Symbol name={icon} size={18} /><span>{t(label)}</span><Symbol name="arrowForward" size={16} /></a></li>)}
          </ul>
        </div>
      </aside>
    </div>
  </div>
}

/** SIGNATURE-02 · Conversation Workspace: chronological reading column with a plain-text composer. */
function ConversationWorkspace({ api, conversationId, user, onError }) {
  const [older, setOlder] = useState([]); const [cursor, setCursor] = useState(undefined); const [details, setDetails] = useState(false)
  const [draft, setDraft] = useState(''); const [invalid, setInvalid] = useState(false); const retryKey = useRef(null)
  const composerId = useId(); const write = useProjectWrite(); const earlier = useProjectWrite()
  const onReadError = useCallback(error => { if (denied(error)) { retryKey.current = null; setDraft('') } onError(error) }, [onError])
  const read = useProjectRead(useCallback(signal => api.history(conversationId, null, signal), [api, conversationId]), null, onReadError)
  const conversation = read.data?.conversation
  usePageTrail([{ label: t('Messages'), href: '/messages', ariaLabel: t('Back to Messages Inbox') }, { label: conversation?.context.title ?? t('Conversation') }])
  const nextCursor = cursor === undefined ? read.data?.beforeMessageId ?? null : cursor
  const messages = useMemo(() => {
    const seen = new Map();[...older, ...(read.data?.messages ?? [])].forEach(message => seen.set(message.messageId, message))
    return chronologicalDays([...seen.values()])
  }, [older, read.data])
  const me = user.id?.toLowerCase()

  async function loadEarlier() {
    const result = await earlier.run(signal => api.history(conversationId, nextCursor, signal))
    if (result.ok) { setOlder(rows => [...rows, ...result.value.messages]); setCursor(result.value.beforeMessageId ?? null) }
    else if (denied(result.error)) read.fail(result.error)
  }
  async function send(event) {
    event?.preventDefault()
    if (write.pending) return
    if (!validMessage(draft)) { setInvalid(true); return }
    retryKey.current ??= crypto.randomUUID()
    const key = retryKey.current
    const result = await write.run(signal => api.send(conversationId, draft, key, signal))
    if (result.ok) { retryKey.current = null; setDraft(''); read.reload() }
    else if (denied(result.error)) read.fail(result.error)
  }
  return <div className="aw-thread">
    <header className="aw-thread__head">
      <a className="aw-icon-btn" href="/messages" onClick={followLink} aria-label={t('Back to Messages Inbox')}><Symbol name="arrowBack" size={18} /></a>
      {conversation && <><Pill tone="neutral">{t(contextNames[conversation.context.contextType])}</Pill>
        <h1 id="thread-title" tabIndex={-1} className="aw-thread__title"><bdi>{conversation.context.title}</bdi></h1>
        <button type="button" className="aw-btn aw-btn--ghost" onClick={() => setDetails(true)} aria-haspopup="dialog">
          <span className="aw-faces" aria-hidden="true">{conversation.participants.slice(0, 3).map(person => <Avatar key={person.userId} name={person.fullName} size="xs" />)}</span>
          <span>{t('{count} Participants', { count: conversation.participants.length })}</span></button>
        <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { setOlder([]); setCursor(undefined); read.reload() }} disabled={read.status === 'loading'}><Symbol name="refresh" size={16} /><span>{t('Refresh')}</span></button>
        <LinkButton href={resourcePath(conversation.context)} icon="arrowForward">{t('Open Resource')}</LinkButton></>}
      {!conversation && <h1 id="thread-title" tabIndex={-1} className="aw-thread__title">{t('Conversation')}</h1>}
    </header>
    <section className="aw-thread__canvas" aria-labelledby="thread-title">
      <div className="aw-thread__column">
        {read.status === 'loading' && <Loading label={t('message history')} />}
        {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
        {read.data && <>
          <div className="aw-thread__earlier">{nextCursor
            ? <button type="button" className="aw-btn aw-btn--ghost" onClick={loadEarlier} disabled={earlier.pending}>{earlier.pending ? t('Loading…') : t('Load Earlier Messages')}</button>
            : <span className="aw-muted aw-small">{t('Beginning of conversation')}</span>}</div>
          {earlier.error && <Notice tone="error" action={<button type="button" className="aw-btn aw-btn--secondary aw-btn--small" onClick={loadEarlier}>{t('Retry')}</button>}>{t(earlier.error.message)}</Notice>}
          {!messages.length && <Empty title={t('No messages yet.')} message={t('Write the first message below.')} icon="forum" />}
          {messages.map(day => <section key={day.key} aria-label={dayHeading.format(new Date(day.messages[0].sentAt))}>
            <p className="aw-day-sep"><span>{dayHeading.format(new Date(day.messages[0].sentAt))}</span></p>
            <ol className="aw-messages">{day.messages.map(message => {
              const mine = message.senderUserId?.toLowerCase() === me
              return <li key={message.messageId} className={`aw-message${mine ? ' aw-message--mine' : ''}`}>
                {!mine && <Avatar name={message.senderName} size="sm" />}
                <div className="aw-message__body">
                  <p className="aw-message__meta"><span className="aw-strong">{mine ? t('You') : <bdi>{message.senderName}</bdi>}</span>
                    <time className="aw-mono aw-muted" dateTime={message.sentAt}>{timeFormat.format(new Date(message.sentAt))}</time></p>
                  <p className="aw-message__text" dir="auto">{message.content}</p>
                </div>
              </li>
            })}</ol>
          </section>)}
        </>}
      </div>
    </section>
    {read.data && <footer className="aw-composer">
      <form className="aw-composer__form" onSubmit={send} noValidate aria-busy={write.pending}>
        <label htmlFor={composerId} className="sr-only">{t('Message')}</label>
        <textarea id={composerId} rows={2} maxLength={2000} value={draft} disabled={write.pending} dir="auto"
          placeholder={t('Write a message about {title}…', { title: conversation.context.title })} aria-invalid={invalid} aria-describedby={`${composerId}-hint`}
          onKeyDown={event => { if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) send(event) }}
          onChange={event => { if (draft.trim() !== event.target.value.trim()) retryKey.current = null; setDraft(event.target.value); setInvalid(false) }} />
        <button type="submit" className="aw-btn aw-btn--primary" disabled={write.pending || !draft.trim()}>
          <span>{write.pending ? t('Sending…') : write.error ? t('Retry send') : t('Send')}</span><Symbol name="arrowForward" size={16} /></button>
      </form>
      <p className="aw-composer__meta" id={`${composerId}-hint`}>
        <span className={invalid ? 'aw-text-error' : 'aw-muted'}>{invalid ? t('Enter a message of up to 2,000 characters.') : t('Plain text · Participants are fixed · Ctrl+Enter sends · Refresh for new replies')}</span>
        <span className="aw-mono aw-muted">{draft.length} / 2000</span></p>
      {write.error && <Notice tone="error">{t(write.error.message)} {t('Your message is kept; retrying will not create a duplicate.')}</Notice>}
    </footer>}
    {details && conversation && <Drawer title={t('Conversation Details')} onClose={() => setDetails(false)}
      footer={<button type="button" className="aw-btn aw-btn--secondary" onClick={() => setDetails(false)}>{t('Close')}</button>}>
      <section className="aw-card aw-card--pad aw-card--subtle">
        <p className="aw-label">{t('Related resource')}</p>
        <p className="aw-strong"><bdi>{conversation.context.title}</bdi></p>
        <p className="aw-muted aw-small">{t(contextNames[conversation.context.contextType])} · <Instant value={conversation.createdAt} /></p>
        <LinkButton href={resourcePath(conversation.context)} icon="arrowForward">{t('Open Resource')}</LinkButton>
      </section>
      <h3 className="aw-section-title">{t('Fixed Participants ({count})', { count: conversation.participants.length })}</h3>
      <ul className="aw-list">{conversation.participants.map(person => <li key={person.userId} className="aw-list-row">
        <Avatar name={person.fullName} size="sm" /><span className="aw-grow"><bdi>{person.fullName}</bdi></span>
        {person.userId?.toLowerCase() === me && <Pill tone="outline">{t('You')}</Pill>}</li>)}</ul>
    </Drawer>}
  </div>
}

/** SIGNATURE-03 · New Conversation: assemble a fixed group from the server's eligible recipients for one resource. */
function NewConversation({ api, contextType, resourceId, user, onError }) {
  const [page, setPage] = useState(1); const [selected, setSelected] = useState([]); const write = useProjectWrite()
  const onReadError = useCallback(error => { if (denied(error)) setSelected([]); onError(error) }, [onError])
  const read = useProjectRead(useCallback(signal => api.recipients(contextType, resourceId, page, signal), [api, contextType, resourceId, page]), null, onReadError)
  usePageTrail([{ label: t('Messages'), href: '/messages', ariaLabel: t('Back to Messages Inbox') }, { label: t('New conversation') }])
  const context = read.data?.context
  const toggle = person => setSelected(rows => rows.some(row => row.userId === person.userId) ? rows.filter(row => row.userId !== person.userId) : [...rows, person])
  async function create() {
    if (!selected.length || write.pending) return
    const result = await write.run(signal => api.create(contextType, resourceId, selected.map(person => person.userId), signal))
    if (result.ok) navigate('/messages/' + result.value.conversationId)
    else if (denied(result.error)) read.fail(result.error)
  }
  return <div className="aw-page aw-page--narrow">
    <a className="aw-text-link aw-back" href="/messages" onClick={followLink}><Symbol name="arrowBack" size={16} /><span>{t('Cancel')}</span></a>
    <section className="aw-center-head" aria-labelledby="new-title">
      <Eyebrow>{t('{context} collaboration', { context: t(contextNames[contextType]) })}</Eyebrow>
      <h1 id="new-title" tabIndex={-1}>{t('Assemble Conversation Group')}</h1>
      <p className="aw-small aw-muted">{t('Participants remain fixed after creation (2–8 total)')}</p>
      {context && <div className="aw-resource"><span className="aw-resource__icon" aria-hidden="true"><Symbol name={contextIcon[contextType]} size={20} /></span>
        <p className="aw-strong"><bdi>{context.title}</bdi></p><Pill tone="neutral">{t('{context} context', { context: t(contextNames[contextType]) })}</Pill></div>}
    </section>
    {read.status === 'loading' && <Loading label={t('eligible participants')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {read.data && <>
      <section className="aw-card aw-card--pad aw-group" aria-labelledby="group-title">
        <header className="aw-card__header"><h2 id="group-title" className="aw-label">{t('Selected Group')}</h2><span className="aw-mono">{t('{count} of 8', { count: selected.length + 1 })}</span></header>
        <ul className="aw-tokens" aria-label={t('Selected participants')}>
          <li className="aw-token aw-token--self"><Avatar name={user.fullName} tone="manager" size="xs" /><bdi>{user.fullName}</bdi> ({t('You')})</li>
          {selected.map(person => <li key={person.userId}><button type="button" className="aw-token" onClick={() => toggle(person)} disabled={write.pending}
            aria-label={t('Remove {name}', { name: person.fullName })}><Avatar name={person.fullName} size="xs" /><bdi>{person.fullName}</bdi><Symbol name="close" size={14} /></button></li>)}
        </ul>
        {!selected.length && <p className="aw-small aw-muted">{t('Select at least 1 eligible collaborator to start a conversation.')}</p>}
        {write.error && <Notice tone="error" action={<button type="button" className="aw-btn aw-btn--secondary aw-btn--small" onClick={() => { write.clear(); read.reload() }}>{t('Refresh recipients')}</button>}>{t(write.error.message)}</Notice>}
        <button type="button" className="aw-btn aw-btn--primary aw-btn--block" disabled={!selected.length || write.pending} onClick={create}>{write.pending ? t('Creating…') : t('Create Conversation')}</button>
      </section>
      <section aria-labelledby="eligible-title">
        <header className="aw-section-head"><h2 id="eligible-title">{t('Eligible Collaborators')}</h2><span className="aw-small aw-muted">{t('Select 1–7 additional participants; suppliers from one organization only')}</span></header>
        {read.data.data.length ? <ul className="aw-gallery aw-gallery--2">{read.data.data.map(person => {
          const chosen = selected.some(row => row.userId === person.userId)
          const allowed = canSelectRecipient(selected, person)
          return <li key={person.userId}><button type="button" className="aw-person-card" aria-pressed={chosen} disabled={!allowed || write.pending} onClick={() => toggle(person)}>
            <Avatar name={person.fullName} tone={person.supplierOrganizationId ? 'accent' : 'soft'} />
            <span className="aw-grow"><span className="aw-strong aw-block"><bdi>{person.fullName}</bdi></span><span className="aw-muted aw-small aw-block"><bdi>{person.organizationName}</bdi></span>
              {!allowed && <span className="aw-small aw-text-warning aw-block">{selected.length >= 7 ? t('Group is full') : t('Another supplier organization is already selected')}</span>}</span>
            <span className="aw-check" aria-hidden="true"><Symbol name={chosen ? 'checkCircle' : 'add'} size={18} /></span>
          </button></li>
        })}</ul> : <Empty title={t('No eligible participants on this page.')} icon="group" />}
        <Pager page={read.data.page} onPage={setPage} label={t('Recipient pagination')} />
      </section>
    </>}
  </div>
}
