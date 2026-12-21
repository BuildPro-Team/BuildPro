import { useCallback, useMemo, useState } from 'react'
import { navigate } from '../../app/navigation.js'
import { ProjectFailure, ProjectLoading, ProjectNotice } from '../project-management/ProjectControls.jsx'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { createNotificationApi } from './notificationApi.js'
import { localDateFormat, t } from '../../i18n/i18n.js'
import { Icon } from '../../components/Icon.jsx'
import { EmptyState } from '../../components/EmptyState.jsx'

const time = localDateFormat({ dateStyle: 'medium', timeStyle: 'short' })

export function NotificationInbox({ auth }) {
  const api = useMemo(() => createNotificationApi(auth.request), [auth.request])
  const [pages, setPages] = useState([null])
  const cursor = pages.at(-1)
  const { retry } = auth
  const onError = useCallback(error => { if (error.status === 401) retry() }, [retry])
  const load = useCallback(async signal => {
    const [page, unread] = await Promise.all([api.list(cursor, signal), api.count(signal)])
    return { page, unread }
  }, [api, cursor])
  const read = useProjectRead(load, null, onError)
  const write = useProjectWrite()

  async function act(id, open) {
    const result = await write.run(signal => open ? api.open(id, signal) : api.markRead(id, signal))
    if (result.error) onError(result.error)
    if (result.ok) {
      if (open) navigate(result.value)
      else read.reload()
    }
  }

  function move(next) {
    write.clear()
    setPages(next)
  }

  return <section className="projects-page">
    <header className="project-page-header">
      <div>
        <h1>{t("Notifications")}</h1>
        {read.data && <p role="status">{t('{count} unread', { count: read.data.unread })}</p>}
      </div>
      <button type="button" className="auth-secondary" disabled={write.pending} onClick={() => {
        if (cursor) move([null])
        else { write.clear(); read.reload() }
      }}>{t("Refresh notifications")}</button>
    </header>
    {read.status === 'loading' && <ProjectLoading label={t("notifications")} />}
    {read.status === 'error' && <ProjectFailure error={read.error} onRetry={read.reload} />}
    <ProjectNotice error={write.error} />
    {read.data && <>
      {!read.data.page.data.length && <EmptyState role="status" variant="inbox" title={t("No notifications yet.")} message={t("Updates about your Projects, requests and orders will appear here.")} />}
      <ul className="rfq-list" aria-label={t("Notifications")}>{read.data.page.data.map(row => <li className={`project-panel bp-record notification-row${row.isRead ? '' : ' notification-row--unread'}`} key={row.notificationId}>
        <span className="bp-record__icon" aria-hidden="true"><Icon name="bell" size={20} /></span>
        <p><strong>{row.content}</strong></p>
        <p>{row.isRead ? t('Read') : t('Unread')} · <time dateTime={row.createdAt}>{time.format(new Date(row.createdAt))}</time></p>
        <div className="project-actions">
          <button type="button" className="auth-secondary" disabled={write.pending}
            onClick={() => act(row.notificationId, true)}>{t("Open resource")}</button>
          {!row.isRead && <button type="button" className="auth-secondary" disabled={write.pending}
            onClick={() => act(row.notificationId, false)}>{t("Mark as read")}</button>}
        </div>
      </li>)}</ul>
      <div className="project-actions">
        {pages.length > 1 && <button type="button" className="auth-secondary" disabled={write.pending}
          onClick={() => move(pages.slice(0, -1))}>{t("Newer notifications")}</button>}
        {read.data.page.nextCursor && <button type="button" className="auth-secondary" disabled={write.pending}
          onClick={() => move([...pages, read.data.page.nextCursor])}>{t("Older notifications")}</button>}
      </div>
    </>}
  </section>
}
