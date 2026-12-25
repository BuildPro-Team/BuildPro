import { useCallback } from 'react'
import { followLink } from '../../app/navigation.js'
import { readDashboard } from '../dashboard/dashboardApi.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { supplierManage } from '../supplier-catalog/supplierValidation.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Empty, Failure, Instant, LinkButton, Loading, Notice, Pill } from '../manager-workspace/ManagerKit.jsx'
import { PhotoHero, StatRow } from '../procurement-workspace/ProcurementKit.jsx'
import { ownProfileOrAbsent, supplierFailure } from './supplierModel.js'

const availability = ['AVAILABLE', 'UNAVAILABLE', 'UNSPECIFIED']

/** SU-01 · Supplier Dashboard. Figures are the server's totals for your organization; nothing is estimated. */
export function SupplierDashboard({ auth, apis }) {
  const user = auth.current.user
  usePageTrail([{ workspace: true }, { label: t('Supplier Command Center') }])
  const dashboard = useProjectRead(useCallback(signal => readDashboard(auth.request, 'SUPPLIER', signal), [auth.request]))
  const profile = useProjectRead(useCallback(signal => ownProfileOrAbsent(apis.suppliers, signal), [apis.suppliers]))
  const listingCounts = useProjectRead(useCallback(async signal => {
    if (!profile.data) return null
    const pages = await Promise.all(availability.map(status => apis.suppliers.ownListings({ availabilityStatus: status, page: 1, pageSize: 1 }, signal)))
    return Object.fromEntries(availability.map((status, index) => [status, pages[index].page.totalItems]))
  }, [apis.suppliers, profile.data]))
  const orders = useProjectRead(useCallback(signal => apis.orders.list(true, 1, signal), [apis.orders]))
  const counts = Object.fromEntries((dashboard.data?.metrics ?? []).map(metric => [metric.key, metric.count]))
  const value = key => dashboard.status === 'ready' ? formatNumber(counts[key]) : '—'
  const company = profile.data?.resource
  const shipmentTotal = (counts.preparingShipments ?? 0) + (counts.inTransitShipments ?? 0) + (counts.deliveredShipments ?? 0)
  const width = key => shipmentTotal ? `${(counts[key] / shipmentTotal) * 100}%` : '0%'

  return <div className="aw-page">
    <TopbarActions>
      <LinkButton href={`${supplierManage}`} icon="storefront">{t('Supplier Profile')}</LinkButton>
      <LinkButton href="/supplier/rfqs" variant="primary" icon="requestQuote">{t('RFQ Invitations')}</LinkButton>
    </TopbarActions>
    <PhotoHero image="warehouse" titleId="su-dashboard-title" eyebrow={t('Supplier Workspace')} title={t('Welcome back, {name}', { name: user.fullName })}
      lede={t('RFQ invitations, quotations, purchase orders and shipments for your supplier organization.')}
      caption={company && <><span className="aw-label pcw-on-dark">{t('Supplier profile')}</span><strong><bdi>{company.companyName}</bdi></strong>
        <Pill tone={company.status === 'ACTIVE' ? 'success' : 'warning'}>{company.status === 'ACTIVE' ? t('Active') : t('Inactive')}</Pill></>}>
      <StatRow note={t('Complete server totals for your supplier organization.')} items={[
        { key: 'openInvitations', label: t('Open RFQ invitations'), value: value('openInvitations') },
        { key: 'draftQuotations', label: t('Draft quotations'), value: value('draftQuotations'), alert: counts.draftQuotations > 0 },
        { key: 'submittedQuotations', label: t('Submitted quotations'), value: value('submittedQuotations') },
        { key: 'issuedOrders', label: t('Issued purchase orders'), value: value('issuedOrders') },
      ]} />
    </PhotoHero>
    {dashboard.status === 'error' && <Failure error={dashboard.error} onRetry={dashboard.reload} />}
    <div className="aw-split aw-split--7-5">
      <section className="aw-card aw-card--pad" aria-labelledby="su-queue-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Server-ordered preview')}</p><h2 id="su-queue-title">{t('Open RFQ Invitation Queue')}</h2></div>
          <Pill tone="info">{t('{count} open', { count: value('openInvitations') })}</Pill></header>
        <div className="pcw-reserve">{dashboard.status === 'loading' && <Loading label={t('dashboard')} />}
        {dashboard.status === 'ready' && (dashboard.data.preview.length ? <ol className="pcw-rows">{dashboard.data.preview.map((row, index) =>
          <li key={row.href}><a className="pcw-row sw-row-link" href={row.href} onClick={followLink}>
            <span className="aw-mono aw-muted" aria-hidden="true">{String(index + 1).padStart(2, '0')}</span>
            <span className="aw-grow aw-strong"><bdi>{row.title}</bdi></span><Symbol name="arrowForward" size={16} /></a></li>)}</ol>
          : <Empty title={t('No invitations are open for responses.')} icon="requestQuote" />)}</div>
        <p className="aw-small aw-muted">{t('Shows up to 5 open invitations with the nearest response deadline first.')}</p>
        <LinkButton href="/supplier/rfqs" icon="arrowForward">{t('All RFQ invitations')}</LinkButton>
      </section>
      <section className="aw-card aw-card--pad" aria-labelledby="su-shipments-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Fulfillment')}</p><h2 id="su-shipments-title">{t('Shipment Lifecycle')}</h2></div></header>
        <div className="sw-distribution" role="img" aria-label={t('{preparing} preparing, {transit} in transit, {delivered} delivered', { preparing: value('preparingShipments'), transit: value('inTransitShipments'), delivered: value('deliveredShipments') })}>
          <span className="sw-distribution__neutral" style={{ inlineSize: width('preparingShipments') }} />
          <span className="sw-distribution__accent" style={{ inlineSize: width('inTransitShipments') }} />
          <span className="sw-distribution__success" style={{ inlineSize: width('deliveredShipments') }} />
        </div>
        <dl className="sw-legend-grid">
          <div><dt><span className="sw-dot sw-dot--neutral" />{t('Preparing')}</dt><dd className="aw-mono">{value('preparingShipments')}</dd></div>
          <div><dt><span className="sw-dot sw-dot--accent" />{t('In transit')}</dt><dd className="aw-mono">{value('inTransitShipments')}</dd></div>
          <div><dt><span className="sw-dot sw-dot--success" />{t('Delivered')}</dt><dd className="aw-mono">{value('deliveredShipments')}</dd></div>
        </dl>
        <LinkButton href="/supplier/deliveries" icon="localShipping">{t('Open shipments')}</LinkButton>
      </section>
    </div>
    <div className="aw-split aw-split--7-5">
      <section className="aw-card aw-card--pad" aria-labelledby="su-orders-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Latest loaded page')}</p><h2 id="su-orders-title">{t('Purchase Orders')}</h2></div>
          <span className="aw-small aw-muted">{t('{count} issued in total', { count: value('issuedOrders') })}</span></header>
        <div className="pcw-reserve">{orders.status === 'loading' && <Loading label={t('purchase orders')} />}
        {orders.status === 'error' && <Failure error={orders.error} onRetry={orders.reload} />}
        {orders.data && (orders.data.data.length ? <ul className="pcw-rows">{orders.data.data.slice(0, 5).map(row => <li key={row.purchaseOrderId} className="pcw-row">
          <span className="pcw-row__text"><strong className="aw-mono"><bdi>{row.poNumber}</bdi></strong><span className="aw-small aw-muted"><bdi>{row.rfqTitle}</bdi> · <Instant value={row.orderedAt} /></span></span>
          <a className="aw-text-link" href={`/supplier/purchase-orders/${row.purchaseOrderId}/deliveries`} onClick={followLink} aria-label={t('Fulfill order {number}', { number: row.poNumber })}>{t('Fulfillment')}</a></li>)}</ul>
          : <Empty title={t('No issued purchase orders.')} icon="receiptLong" />)}</div>
        <LinkButton href="/supplier/purchase-orders" icon="arrowForward">{t('All purchase orders')}</LinkButton>
      </section>
      <section className="aw-card aw-card--pad" aria-labelledby="su-listings-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Catalog presence')}</p><h2 id="su-listings-title">{t('Material Listings')}</h2></div></header>
        <div className="pcw-reserve">
        {profile.status === 'error' && <Failure error={supplierFailure(profile.error)} onRetry={profile.reload} />}
        {profile.status === 'ready' && !company && <Notice tone="warning" action={<LinkButton href={supplierManage} variant="primary">{t('Initialize profile')}</LinkButton>}>
          {t('Your organization has no supplier profile yet. Create it before listing materials.')}</Notice>}
        {company?.status === 'INACTIVE' && <Notice tone="warning" action={<LinkButton href={supplierManage}>{t('Review profile')}</LinkButton>}>
          {t('Your supplier profile is inactive. Activate it to change listings.')}</Notice>}
        {profile.status !== 'ready' ? null : !company ? <p className="aw-muted">{t('Listings become available once your supplier profile exists.')}</p>
          : listingCounts.status === 'error' ? <Failure error={supplierFailure(listingCounts.error)} onRetry={listingCounts.reload} />
          : <dl className="sw-pipeline">{availability.map(status => <div key={status} className={`sw-pipeline__step sw-pipeline__step--${status === 'AVAILABLE' ? 'success' : status === 'UNAVAILABLE' ? 'error' : 'neutral'}`}>
            <dt>{t({ AVAILABLE: 'Available', UNAVAILABLE: 'Unavailable', UNSPECIFIED: 'Unspecified' }[status])}</dt>
            <dd className="aw-mono">{listingCounts.data ? formatNumber(listingCounts.data[status]) : '—'}</dd></div>)}</dl>}
        </div>
        <p className="aw-small aw-muted">{t('Availability is your indication to buyers, not a stock quantity.')}</p>
        <LinkButton href="/supplier-catalog/listings" icon="inventory2">{t('Manage listings')}</LinkButton>
      </section>
    </div>
  </div>
}
