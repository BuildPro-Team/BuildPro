import { useCallback, useState } from 'react'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, localDateFormat, t } from '../../i18n/i18n.js'
import { Drawer, Eyebrow, Failure, Loading, Pill } from '../manager-workspace/ManagerKit.jsx'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { filterLogs, logSeverities, redact } from './adminModel.js'

const stamp = localDateFormat({ dateStyle: 'medium', timeStyle: 'medium', timeZone: 'UTC' })
const severityTone = { INFO: 'info', WARN: 'warning', ERROR: 'error' }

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
      <div className="aw-kv"><dt>{t('Administrative audit trail')}</dt><dd>{t('Server log only (not queryable here)')}</dd></div>
      <div className="aw-kv"><dt>{t('Checked (UTC)')}</dt><dd className="aw-mono"><time dateTime={status.checkedAt}>{stamp.format(new Date(status.checkedAt))}</time></dd></div>
    </dl>
  </section>
}

/** AD-07 · System Monitoring & Logs. `telemetry` is null until a sanitized observability endpoint is configured. */
export function SystemMonitoring({ telemetry, source }) {
  const [severity, setSeverity] = useState('ALL'); const [open, setOpen] = useState(null)
  const events = telemetry?.events ?? []
  const visible = filterLogs(events, severity)
  const count = level => events.filter(event => event.severity === level).length
  const selected = events.find(event => event.eventId === open)
  return <div className="aw-page">
    <section className="aw-banner aw-banner--plain" aria-labelledby="monitoring-title">
      <div className="aw-banner__text"><Eyebrow>{t('Sanitized platform events')}</Eyebrow><h1 id="monitoring-title" tabIndex={-1}>{t('System Monitoring & Logs')}</h1>
        <p className="aw-lede">{t('Read-only observability for authentication, tenant lifecycle and service health. Live telemetry requires a backend observability endpoint.')}</p></div>
    </section>
    {typeof source?.system === 'function' && <SystemStatus source={source} />}
    <dl className="ad-metrics">
      <div><dt>{t('Telemetry source')}</dt><dd>{telemetry ? <Pill tone="warning">{t(telemetry.source)}</Pill> : <Pill tone="neutral">{t('Not configured')}</Pill>}</dd></div>
      <div><dt>{t('Uptime')}</dt><dd className="aw-muted">{t('Not configured')}</dd></div>
      <div><dt>{t('Latency')}</dt><dd className="aw-muted">{t('Not configured')}</dd></div>
      <div><dt>{t('Events loaded')}</dt><dd className="aw-mono">{telemetry ? formatNumber(events.length) : '—'}</dd></div>
    </dl>
    {!telemetry ? <section className="ad-console ad-console--empty" aria-labelledby="telemetry-empty">
      <Symbol name="visibilityOff" size={28} /><h2 id="telemetry-empty">{t('Telemetry not configured')}</h2>
      <p>{t('Platform logs, latency metrics and audit streams need dedicated, sanitized observability endpoints that are not connected. No events or health figures are invented.')}</p>
    </section> : <section className="ad-console" aria-labelledby="console-title">
      <header className="ad-console__head"><h2 id="console-title" className="aw-mono">{t('Log stream · sanitized')}</h2>
        <div className="ad-console__filters" role="group" aria-label={t('Filter by severity')}>{['ALL', ...logSeverities].map(level => <button key={level} type="button" aria-pressed={severity === level} onClick={() => setSeverity(level)}>
          {level === 'ALL' ? t('All') : level}{level !== 'ALL' && <span className="aw-mono"> {formatNumber(count(level))}</span>}</button>)}</div></header>
      <div className="aw-table-wrap ad-console__table"><table className="aw-table">
        <caption className="sr-only">{t('Sanitized log events')}</caption>
        <thead><tr><th scope="col">{t('Timestamp (UTC)')}</th><th scope="col">{t('Severity')}</th><th scope="col">{t('Service')}</th><th scope="col">{t('Sanitized message')}</th><th scope="col">{t('Correlation ID')}</th></tr></thead>
        <tbody>{visible.map(event => <tr key={event.eventId}>
          <td className="aw-mono"><time dateTime={event.timestamp}>{stamp.format(new Date(event.timestamp))}</time></td>
          <td><Pill tone={severityTone[event.severity]} mono>{event.severity}</Pill></td><td className="aw-mono">{event.service}</td>
          <td><button type="button" className="ad-console__open" onClick={() => setOpen(event.eventId)}>{redact(event.message)}</button></td>
          <td className="aw-mono">{event.correlationId}</td></tr>)}</tbody></table></div>
      {!visible.length && <p className="ad-console__none">{t('No events at this severity.')}</p>}
    </section>}
    {selected && <Drawer tone="dark" kicker={<span className="aw-mono">{selected.correlationId}</span>} title={t('Sanitized event details')} onClose={() => setOpen(null)}
      footer={<button type="button" className="aw-btn aw-btn--secondary" onClick={() => setOpen(null)}>{t('Close')}</button>}>
      <dl className="aw-facts"><div className="aw-kv"><dt>{t('Timestamp (UTC)')}</dt><dd className="aw-mono">{stamp.format(new Date(selected.timestamp))}</dd></div>
        <div className="aw-kv"><dt>{t('Service and severity')}</dt><dd>{selected.service} · {selected.severity}</dd></div></dl>
      <h3 className="aw-section-title">{t('Sanitized summary')}</h3><p className="aw-reading">{redact(selected.message)}</p>
      <p className="aw-small aw-muted">{t('Tokens, credentials, connection strings and raw database payloads must be removed before ingestion; the interface also redacts recognizable secrets.')}</p>
    </Drawer>}
  </div>
}
