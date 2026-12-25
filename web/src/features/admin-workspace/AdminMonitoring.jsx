import { useCallback } from 'react'
import { formatNumber, localDateFormat, t } from '../../i18n/i18n.js'
import { Failure, Loading, Pill } from '../manager-workspace/ManagerKit.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'

const stamp = localDateFormat({ dateStyle: 'medium', timeStyle: 'medium', timeZone: 'UTC' })
const operationLabels = { UserRoles: 'Account role update', UserStatus: 'Account status update',
  OrganizationCreated: 'Organization registration', OrganizationStatus: 'Organization status update' }
const outcomeTones = { Committed: 'success', Rejected: 'warning', Unavailable: 'error' }

/** Sanitized live status from /api/v1/admin/system: availability and schema metadata only, never resource figures. */
function SystemStatus({ source }) {
  const load = useCallback(signal => source.system(signal), [source])
  const read = useProjectRead(load)
  if (read.status === 'loading') return <Loading label={t('system status')} />
  if (read.status === 'error') return <Failure error={read.error} onRetry={read.reload} />
  const status = read.data
  return <section className="aw-card aw-card--pad" aria-labelledby="system-status-title">
    <h2 id="system-status-title">{t('Live system status')}</h2>
    <dl className="aw-facts">
      <div className="aw-kv"><dt>{t('API')}</dt><dd><Pill tone="success">{t('Available')}</Pill></dd></div>
      <div className="aw-kv"><dt>{t('Database connectivity')}</dt><dd><Pill tone="success">{t('Available')}</Pill> <span className="aw-mono">PostgreSQL {status.databaseMajorVersion}</span></dd></div>
      <div className="aw-kv"><dt>{t('Schema version')}</dt><dd className="aw-mono"><bdi>{status.schemaVersion ?? '—'}</bdi></dd></div>
      <div className="aw-kv"><dt>{t('Pending migrations')}</dt><dd className="aw-mono">{formatNumber(status.pendingMigrations)}</dd></div>
      <div className="aw-kv"><dt>{t('Application version')}</dt><dd className="aw-mono"><bdi>{status.applicationVersion}</bdi></dd></div>
      <div className="aw-kv"><dt>{t('Environment')}</dt><dd className="aw-mono"><bdi>{status.environment}</bdi></dd></div>
      <div className="aw-kv"><dt>{t('Checked (UTC)')}</dt><dd className="aw-mono"><time dateTime={status.checkedAt}>{stamp.format(new Date(status.checkedAt))}</time></dd></div>
    </dl>
  </section>
}

export function SystemMonitoring({ source }) {
  const load = useCallback(signal => source.events(signal), [source])
  const events = useProjectRead(load)
  return <div className="aw-page">
    <section className="aw-banner aw-banner--plain">
      <div className="aw-banner__text"><h1 tabIndex={-1}>{t("System Monitoring & Logs")}</h1></div>
    </section>
    <SystemStatus source={source} />
    <section className="aw-card aw-card--pad" aria-labelledby="system-events-title">
      <h2 id="system-events-title">{t("Recent administration events")}</h2>
      <p>{t("This API instance shows up to 100 events from the last 24 hours. Restarting clears the view.")}</p>
      {events.status === 'loading' ? <Loading label={t('administration events')} />
        : events.status === 'error' ? <Failure error={events.error} onRetry={events.reload} />
        : events.data.length === 0 ? <p>{t('No recent administration events.')}</p>
        : <div className="aw-table-wrap"><table className="aw-table">
          <thead><tr><th scope="col">{t("Timestamp (UTC)")}</th><th scope="col">{t("Operation")}</th><th scope="col">{t("Outcome")}</th></tr></thead>
          <tbody>{events.data.map(({ timestamp, operation, outcome }, index) => <tr key={index}>
            <td><time dateTime={timestamp}>{stamp.format(new Date(timestamp))}</time></td>
            <td>{t(operationLabels[operation])}</td><td><Pill tone={outcomeTones[outcome]}>{t(outcome)}</Pill></td>
          </tr>)}</tbody>
        </table></div>}
    </section>
  </div>
}
