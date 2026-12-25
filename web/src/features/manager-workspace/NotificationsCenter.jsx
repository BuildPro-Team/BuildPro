import { useEffect, useMemo, useState } from 'react'
import { navigate } from '../../app/navigation.js'
import { createNotificationApi } from '../notifications/notificationApi.js'
import { useProjectWrite } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, localDateFormat, t } from '../../i18n/i18n.js'
import { Empty, Failure, Loading, Notice } from './ManagerKit.jsx'
import { groupByDay, notificationsChanged } from './managerPresentation.js'


const icons = {
  MaterialRequestSubmitted: 'taskAlt', MaterialRequestApproved: 'checkCircle', MaterialRequestRejected: 'error', MaterialRequestModificationRequested: 'edit',
  RfqInvitation: 'requestQuote', QuotationSubmitted: 'requestQuote', PurchaseOrderIssued: 'receiptLong',
  DeliveryDispatched: 'localShipping', DeliveryArrived: 'localShipping', DeliveryReceiptConfirmed: 'checkCircle', NewMessage: 'forum',
}
const buckets = { TODAY: 'Today', YESTERDAY: 'Yesterday', THIS_WEEK: 'Earlier this week', EARLIER: 'Older' }
const stamp = localDateFormat({ dateStyle: 'medium', timeStyle: 'short' })

/** SIGNATURE-04 · Notifications Center. Counts come from the unread-count endpoint shared with the top bar. */
export function NotificationsCenter({ auth }) {
  const api = useMemo(() => createNotificationApi(auth.request), [auth.request])
  const [state, setState] = useState({ status: 'loading', rows: [], cursor: null, error: null })
  const [unread, setUnread] = useState(null); const [tab, setTab] = useState('ALL'); const [version, setVersion] = useState(0)
  const [message, setMessage] = useState(null)
  const more = useProjectWrite(); const action = useProjectWrite()
  usePageTrail([{ label: t('Executive Attention Stream') }])

  useEffect(() => {
    const controller = new AbortController()
    queueMicrotask(() => { if (!controller.signal.aborted) setState(previous => ({ ...previous, status: 'loading', error: null })) })
    Promise.all([api.list(null, controller.signal), api.count(controller.signal)]).then(([page, count]) => {
      if (controller.signal.aborted) return
      setState({ status: 'ready', rows: page.data, cursor: page.nextCursor ?? null, error: null }); setUnread(count)
    }, error => { if (!controller.signal.aborted && error.name !== 'AbortError') setState({ status: 'error', rows: [], cursor: null, error }) })
    return () => controller.abort()
  }, [api, version])

  async function loadMore() {
    const result = await more.run(signal => api.list(state.cursor, signal))
    if (result.ok) setState(previous => ({ ...previous, rows: [...previous.rows, ...result.value.data.filter(row => !previous.rows.some(entry => entry.notificationId === row.notificationId))], cursor: result.value.nextCursor ?? null }))
  }
  async function markRead(row) {
    const result = await action.run(signal => api.markRead(row.notificationId, signal).then(() => api.count(signal)))
    if (result.ok) {
      setState(previous => ({ ...previous, rows: previous.rows.map(entry => entry.notificationId === row.notificationId ? { ...entry, isRead: true } : entry) }))
      setUnread(result.value); window.dispatchEvent(new Event(notificationsChanged))
    }
  }
  async function open(row) {
    setMessage(null)
    const result = await action.run(signal => api.open(row.notificationId, signal))
    if (result.ok) navigate(result.value)
    else if (result.error) setMessage(result.error.message)
  }
  const visible = state.rows.filter(row => tab === 'ALL' || (tab === 'UNREAD' ? !row.isRead : row.isRead))
  const groups = groupByDay(visible, 'createdAt')
  return <div className="aw-page aw-page--narrow">
    <TopbarActions><button type="button" className="aw-btn aw-btn--secondary aw-btn--topbar" onClick={() => setVersion(value => value + 1)}><Symbol name="refresh" size={18} /><span>{t('Refresh')}</span></button></TopbarActions>
    <section className="aw-attention" aria-labelledby="notifications-title">
      <p className="aw-attention__numeral aw-mono" aria-hidden="true">{unread === null ? '—' : formatNumber(unread)}</p>
      <div><p className="aw-label">{t('Unread attention')}</p><h1 id="notifications-title" tabIndex={-1}>{t('Notifications Center')}</h1>
        <p className="sr-only">{unread === null ? '' : t('{count} unread notifications', { count: unread })}</p>
        <p className="aw-small aw-muted">{t('Opening a resource does not mark a notification as read')}</p></div>
      <div className="aw-tabs" role="group" aria-label={t('Notification view')}>
        {[['ALL', 'All'], ['UNREAD', 'Unread'], ['READ', 'Read']].map(([value, label]) =>
          <button key={value} type="button" aria-pressed={tab === value} onClick={() => setTab(value)}>{t(label)}</button>)}
      </div>
    </section>
    {message && <Notice tone="error">{t(message)}</Notice>}
    {action.error && !message && <Notice tone="error">{t(action.error.message)}</Notice>}
    {state.status === 'loading' && !state.rows.length && <Loading label={t('notifications')} />}
    {state.status === 'error' && <Failure error={state.error} onRetry={() => setVersion(value => value + 1)} />}
    {state.status === 'ready' && (groups.length ? <div className="aw-stream">{groups.map(([bucket, rows]) => <section key={bucket} aria-labelledby={`bucket-${bucket}`}>
      <h2 id={`bucket-${bucket}`} className="aw-label">{t(buckets[bucket])}</h2>
      <ol className="aw-stream__list">{rows.map(row => <li key={row.notificationId} className={`aw-stream__item${row.isRead ? '' : ' aw-stream__item--unread'}`}>
        <span className="aw-stream__icon" aria-hidden="true"><Symbol name={icons[row.notificationType] ?? 'notifications'} size={18} /></span>
        <div className="aw-stream__body">
          <p className="aw-stream__text">{!row.isRead && <span className="aw-unread-dot"><span className="sr-only">{t('Unread:')} </span></span>}{t(row.content)}</p>
          <time className="aw-mono aw-muted aw-small" dateTime={row.createdAt}>{stamp.format(new Date(row.createdAt))}</time>
        </div>
        <div className="aw-stream__actions">
          {!row.isRead && <button type="button" className="aw-text-btn" disabled={action.pending} onClick={() => markRead(row)}>{t('Mark as Read')}</button>}
          <button type="button" className="aw-btn aw-btn--secondary aw-btn--small" disabled={action.pending} onClick={() => open(row)}>{t('Open Resource')}</button>
        </div>
      </li>)}</ol>
    </section>)}</div> : <Empty title={tab === 'UNREAD' ? t('No unread notifications loaded.') : tab === 'READ' ? t('No read notifications loaded.') : t('No notifications yet.')} icon="notifications" />)}
    {state.status === 'ready' && <div className="aw-stream__more">
      {state.cursor ? <button type="button" className="aw-btn aw-btn--secondary" onClick={loadMore} disabled={more.pending}>{more.pending ? t('Loading…') : t('Load More')}</button>
        : state.rows.length > 0 && <span className="aw-muted aw-small">{t('All notifications loaded')}</span>}
      {more.error && <Notice tone="error">{t(more.error.message)}</Notice>}
      {tab !== 'ALL' && state.cursor && <p className="aw-small aw-muted">{t('Unread and Read views filter the notifications loaded so far.')}</p>}
    </div>}
  </div>
}
