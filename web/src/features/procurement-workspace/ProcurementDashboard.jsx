import { useCallback } from 'react'
import { followLink } from '../../app/navigation.js'
import { readDashboard } from '../dashboard/dashboardApi.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { ProjectCover } from '../../components/ArchitecturalImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Empty, Failure, LinkButton, Loading, Pill } from '../manager-workspace/ManagerKit.jsx'
import { PhotoHero, StatRow } from './ProcurementKit.jsx'

const projectPreview = 6

/** PO-01 · Procurement Dashboard. Counts are the server's authorized dashboard totals; nothing is estimated. */
export function ProcurementDashboard({ auth, projects }) {
  const user = auth.current.user
  const dashboard = useProjectRead(useCallback(signal => readDashboard(auth.request, 'PROCUREMENT_OFFICER', signal), [auth.request]))
  const active = useProjectRead(useCallback(signal => projects.list({ pageSize: projectPreview, status: 'ACTIVE' }, signal), [projects]))
  usePageTrail([{ workspace: true }, { label: t('Procurement Command Center') }])
  const counts = Object.fromEntries((dashboard.data?.metrics ?? []).map(metric => [metric.key, metric.count]))
  const primary = active.data?.data[0]
  const value = key => dashboard.status === 'ready' ? formatNumber(counts[key]) : '—'

  return <div className="aw-page">
    <TopbarActions>
      <LinkButton href="/supplier-catalog" icon="travelExplore">{t('Supplier Discovery')}</LinkButton>
      <LinkButton href="/purchase-orders" variant="primary" icon="receiptLong">{t('Purchase Orders')}</LinkButton>
    </TopbarActions>
    <PhotoHero image="warehouse" titleId="po-dashboard-title" eyebrow={t('Procurement Officer Workspace')}
      title={t('Welcome back, {name}', { name: user.fullName })}
      lede={t('Approved project demand, sourcing events, supplier quotations and purchase orders across the Projects you are assigned to.')}
      caption={primary && <><span className="aw-label pcw-on-dark">{t('Primary active Project')}</span><strong><bdi>{primary.name}</bdi></strong>
        <LinkButton href={`/projects/${primary.projectId}/rfqs`} variant="accent" icon="requestQuote">{t('Open RFQ Workspace')}</LinkButton></>}>
      <StatRow note={t('Complete server totals for your assigned Projects.')} items={[
        { key: 'approvedRequests', label: t('Approved requests'), value: value('approvedRequests') },
        { key: 'openRfqs', label: t('Open RFQs'), value: value('openRfqs') },
        { key: 'submittedQuotations', label: t('Submitted quotations'), value: value('submittedQuotations') },
        { key: 'ordersAwaitingFulfillment', label: t('Orders awaiting fulfillment'), value: value('ordersAwaitingFulfillment'), alert: counts.ordersAwaitingFulfillment > 0 },
      ]} />
    </PhotoHero>
    {dashboard.status === 'error' && <Failure error={dashboard.error} onRetry={dashboard.reload} />}
    <div className="aw-split aw-split--7-5">
      <section className="aw-card aw-card--pad" aria-labelledby="po-queue-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Server-ordered preview')}</p><h2 id="po-queue-title">{t('Open RFQs Ordered by Deadline')}</h2></div>
          <Pill tone="info">{t('{count} open', { count: value('openRfqs') })}</Pill></header>
        <div className="pcw-reserve">{dashboard.status === 'loading' && <Loading label={t('dashboard')} />}
        {dashboard.status === 'ready' && (dashboard.data.preview.length ? <ol className="pcw-rows">{dashboard.data.preview.map((row, index) =>
          <li key={row.href}><a className="pcw-row sw-row-link" href={row.href} onClick={followLink}>
            <span className="aw-mono aw-muted" aria-hidden="true">{String(index + 1).padStart(2, '0')}</span>
            <span className="aw-grow aw-strong"><bdi>{row.title}</bdi></span><Symbol name="arrowForward" size={16} /></a></li>)}</ol>
          : <Empty title={t('No issued RFQs are open for responses.')} icon="requestQuote" />)}</div>
        <p className="aw-small aw-muted">{t('Shows up to 5 issued RFQs with the nearest response deadline first.')}</p>
      </section>
      <section className="aw-card aw-card--pad" aria-labelledby="po-pipeline-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Sourcing pipeline')}</p><h2 id="po-pipeline-title">{t('Procurement Lifecycle')}</h2></div></header>
        <dl className="sw-pipeline">
          {[['approvedRequests', 'Approved demand', 'success'], ['draftRfqs', 'Draft RFQs', 'neutral'], ['openRfqs', 'Open RFQs', 'accent'], ['submittedQuotations', 'Quotations', 'warning'], ['issuedOrders', 'Issued orders', 'success']].map(([key, label, tone]) =>
            <div key={key} className={`sw-pipeline__step sw-pipeline__step--${tone}`}><dt>{t(label)}</dt><dd className="aw-mono">{value(key)}</dd></div>)}
        </dl>
        <p className="aw-small aw-muted">{t('Approved requests include demand that has already been sourced.')}</p>
      </section>
    </div>
    <section aria-labelledby="po-projects-title">
      <header className="aw-section-head"><h2 id="po-projects-title">{t('Assigned Project Overview')}</h2>
        {active.data && <span className="aw-small aw-muted">{t('Showing {shown} of {total} active Projects', { shown: active.data.data.length, total: active.data.page.totalItems })}</span>}</header>
      <div className="pcw-reserve pcw-reserve--gallery">{active.status === 'loading' && <Loading label={t('Projects')} />}
      {active.status === 'error' && <Failure error={active.error} onRetry={active.reload} />}
      {active.data && (active.data.data.length ? <ul className="aw-gallery aw-gallery--3">{active.data.data.map(project => <li key={project.projectId}>
        <article className="aw-card pcw-card">
          <div className="pcw-card-media"><ProjectCover projectId={project.projectId} sizes="(max-width: 760px) 100vw, 33vw" /><span className="pcw-card-media__tag"><span className="pcw-illustrative">{t('Illustrative Cover')}</span></span></div>
          <div className="pcw-card__body"><h3><bdi>{project.name}</bdi></h3><Pill tone="success">{t('Active')}</Pill></div>
          <div className="pcw-card__foot">
            <a className="aw-text-link" href={`/projects/${project.projectId}/rfqs`} onClick={followLink}>{t('RFQ Workspace')}</a>
            <a className="aw-text-link" href={`/projects/${project.projectId}/rfqs/new`} onClick={followLink}>{t('Build RFQ')}</a>
          </div>
        </article></li>)}</ul> : <Empty title={t('You are not assigned to an active Project yet.')} icon="apartment" />)}</div>
    </section>
    <section aria-labelledby="po-shortcuts-title">
      <header className="aw-section-head"><h2 id="po-shortcuts-title">{t('Operational Shortcuts')}</h2></header>
      <ul className="pcw-shortcuts">
        {[['/catalog', 'inventory2', 'Material Catalog', 'Maintain shared materials, units and categories.'],
          ['/supplier-catalog', 'travelExplore', 'Supplier Discovery', 'Browse active suppliers and their listed materials.'],
          [primary ? `/projects/${primary.projectId}/rfqs/new` : '/projects', 'requestQuote', 'RFQ Builder', 'Compose approved demand into a sourcing draft.'],
          ['/purchase-orders', 'receiptLong', 'Issued Purchase Orders', 'Review orders issued from quotations.']].map(([href, icon, title, text]) =>
          <li key={title}><a className="pcw-shortcut" href={href} onClick={followLink}>
            <span className="pcw-shortcut__icon" aria-hidden="true"><Symbol name={icon} size={20} /></span>
            <span className="aw-strong">{t(title)}</span><span className="aw-small aw-muted">{t(text)}</span></a></li>)}
      </ul>
    </section>
  </div>
}
