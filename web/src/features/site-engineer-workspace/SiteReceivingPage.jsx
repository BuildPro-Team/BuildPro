import { useCallback, useMemo } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Day, Empty, Eyebrow, Failure, Instant, Loading, Notice, Pill } from '../manager-workspace/ManagerKit.jsx'
import { shipmentLabel, shipmentTone } from '../manager-workspace/managerLabels.js'
import { shipmentGroups } from './siteModel.js'
import { IllustrativeTag, SiteVisual } from './SiteVisual.jsx'
import './site-workspace.css'

const maxPages = 10

/** SE-07 · Site Receiving Workspace. Receipt actions are offered only for delivered shipments with open lines. */
export function SiteReceivingPage({ deliveries }) {
  const read = useProjectRead(useCallback(async signal => {
    const rows = []; let page = 1; let result
    do { result = await deliveries.list(false, page, signal); rows.push(...result.data); page += 1 } while (page <= result.page.totalPages && page <= maxPages)
    return { rows, total: result.page.totalItems }
  }, [deliveries]))
  usePageTrail([{ workspace: true }, { label: t('Incoming Materials Control Center') }])
  const groups = useMemo(() => shipmentGroups(read.data?.rows ?? []), [read.data])
  const pendingLines = groups.pending.reduce((total, row) => total + row.itemCount - row.confirmedCount, 0)

  return <div className="aw-page">
    <TopbarActions><Pill tone={pendingLines ? 'warning' : 'neutral'}>{t('{count} lines pending in loaded shipments', { count: formatNumber(pendingLines) })}</Pill></TopbarActions>
    <section className="sw-split-hero" aria-labelledby="receiving-title">
      <div className="aw-masthead__card"><Eyebrow>{t('Construction Logistics & Receipt')}</Eyebrow>
        <h1 id="receiving-title" tabIndex={-1}>{t('Site Receiving Workspace')}</h1>
        <p className="aw-lede">{t('Monitor authorized incoming shipments by purchase order and confirm physical material receipts on delivered lines.')}</p>
        {read.data && <dl className="sw-stat-row">
          <div><dt>{t('Receipt pending')}</dt><dd className="aw-mono">{formatNumber(groups.pending.length)}</dd></div>
          <div><dt>{t('Receipt complete')}</dt><dd className="aw-mono">{formatNumber(groups.complete.length)}</dd></div>
          <div><dt>{t('Upcoming')}</dt><dd className="aw-mono">{formatNumber(groups.upcoming.length)}</dd></div>
        </dl>}</div>
      <figure className="sw-media-card"><SiteVisual visual={{ set: 'arch', name: 'logisticsCampus' }} priority sizes="(max-width: 1100px) 100vw, 33vw" icon="localShipping" />
        <figcaption><IllustrativeTag /><span className="sw-on-dark aw-small">{t('Receiving confirms physical quantities line by line; confirmed receipts are permanent.')}</span></figcaption></figure>
    </section>
    {read.status === 'loading' && <Loading label={t('shipments')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {read.status === 'ready' && <>
      {read.data.total > read.data.rows.length && <Notice tone="warning">{t('Showing the first {loaded} of {total} shipments.', { loaded: formatNumber(read.data.rows.length), total: formatNumber(read.data.total) })}</Notice>}
      <section aria-labelledby="pending-title">
        <header className="sw-section-head"><h2 id="pending-title">{t('Delivered — Receipt Pending')}</h2><span className="aw-small aw-muted">{t('Physical receiving per material line')}</span></header>
        {groups.pending.length ? <ul className="aw-gallery aw-gallery--2">{groups.pending.map(row => {
          const percent = row.itemCount ? (row.confirmedCount / row.itemCount) * 100 : 0
          return <li key={row.deliveryId} className="aw-card aw-card--pad sw-shipment">
            <div className="sw-row-top"><span className="aw-mono aw-strong"><bdi>{row.order.poNumber}</bdi></span><Pill tone="warning">{t('Delivered · Receipt pending')}</Pill></div>
            <h3><bdi>{row.order.rfqTitle}</bdi></h3>
            <p className="aw-small">{t('Supplier')}: <strong><bdi>{row.order.supplierName}</bdi></strong></p>
            <dl className="sw-kv-inline aw-mono aw-small"><div><dt>{t('Delivered')}</dt><dd><Instant value={row.deliveredAt} /></dd></div><div><dt>{t('Expected')}</dt><dd><Day value={row.expectedDeliveryDate} fallback="Not set" /></dd></div></dl>
            <div className="sw-progress"><p className="aw-small"><span className="aw-label">{t('Receipt progress')}</span> <span className="aw-mono">{t('{confirmed} of {total} lines confirmed', { confirmed: row.confirmedCount, total: row.itemCount })}</span></p>
              <span className="aw-meter" aria-hidden="true"><span style={{ inlineSize: `${percent}%` }} /></span></div>
            <a className="aw-btn aw-btn--primary" href={'/deliveries/' + row.deliveryId} onClick={followLink} aria-label={t('Inspect and receive {po}', { po: row.order.poNumber })}>
              <Symbol name="taskAlt" size={16} /><span>{t('Inspect & Receive')}</span></a>
          </li>
        })}</ul> : <Empty title={t('No delivered shipments are waiting for your receipt.')} icon="localShipping" />}
      </section>
      <div className="aw-split aw-split--7-5">
        <section className="aw-card aw-card--pad" aria-labelledby="complete-title">
          <h2 id="complete-title">{t('Delivered — Receipt Complete')}</h2>
          {groups.complete.length ? <ul className="aw-list">{groups.complete.map(row => <li key={row.deliveryId}>
            <a className="sw-row-link" href={'/deliveries/' + row.deliveryId} onClick={followLink}>
              <span className="aw-mono aw-strong"><bdi>{row.order.poNumber}</bdi></span><span className="aw-grow"><bdi>{row.order.rfqTitle}</bdi><span className="aw-small aw-muted aw-block"><bdi>{row.order.supplierName}</bdi></span></span>
              <Pill tone="success">{t('{confirmed} of {total} confirmed', { confirmed: row.confirmedCount, total: row.itemCount })}</Pill></a></li>)}</ul>
            : <p className="aw-muted">{t('No fully received shipments yet.')}</p>}
        </section>
        <section className="aw-card aw-card--pad" aria-labelledby="upcoming-title">
          <h2 id="upcoming-title">{t('Upcoming Shipments (Not Yet Delivered)')}</h2>
          {groups.upcoming.length ? <ul className="aw-list">{groups.upcoming.map(row => <li key={row.deliveryId} className="aw-list-row">
            <span className="aw-grow"><span className="aw-mono aw-strong aw-block"><bdi>{row.order.poNumber}</bdi></span><span className="aw-small"><bdi>{row.order.rfqTitle}</bdi></span>
              <span className="aw-small aw-muted aw-block"><bdi>{row.order.supplierName}</bdi> · {t('Expected')} <Day value={row.expectedDeliveryDate} fallback="Not set" /></span></span>
            <Pill tone={shipmentTone[row.status]}>{t(shipmentLabel[row.status] ?? row.status)}</Pill></li>)}</ul>
            : <p className="aw-muted">{t('No shipments are preparing or in transit.')}</p>}
          <p className="aw-small aw-muted">{t('Receipt can be confirmed only after the supplier marks a shipment delivered.')}</p>
        </section>
      </div>
    </>}
  </div>
}
