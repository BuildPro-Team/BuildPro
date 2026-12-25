import { useCallback, useId, useState } from 'react'
import { followLink, navigate, newConversationPath } from '../../app/navigation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Chips, Dialog, Empty, Failure, Instant, Day, LinkButton, Loading, Masthead, Notice, Pager, Pill } from '../manager-workspace/ManagerKit.jsx'
import { DeadlineTag, Quantity } from './ProcurementKit.jsx'
import { boardColumns, invitationLabels, invitationTones, rfqLabels, rfqTones } from './procurementModel.js'

/** PO-05 · RFQ Management Workspace. Opened for a Project, or for one RFQ (its Project board with that RFQ inspected). */
export function RfqWorkspace({ apis, projectId, rfqId, onError }) {
  const lookup = useProjectRead(useCallback(signal => rfqId && !projectId ? apis.rfqs.buyerDetail(rfqId, signal) : Promise.resolve(null), [apis.rfqs, rfqId, projectId]), null, onError)
  if (!projectId && lookup.status === 'loading') return <div className="aw-page"><Loading label={t('RFQ details')} /></div>
  if (!projectId && lookup.status === 'error') return <div className="aw-page"><LinkButton href="/projects" icon="arrowBack">{t('Back to Projects')}</LinkButton><Failure error={lookup.error} onRetry={lookup.reload} /></div>
  const project = projectId ?? lookup.data?.rfq.projectId
  return <RfqBoard key={project} apis={apis} projectId={project} initial={rfqId ?? null} seed={lookup.data} onError={onError} />
}

const statusFilters = ['ALL', 'DRAFT', 'ISSUED', 'CANCELLED']

function RfqBoard({ apis, projectId, initial, seed, onError }) {
  const [page, setPage] = useState(1); const [status, setStatus] = useState('ALL'); const [selected, setSelected] = useState(initial); const [revision, setRevision] = useState(0)
  const switchId = useId()
  const project = useProjectRead(useCallback(signal => apis.projects.detail(projectId, signal), [apis.projects, projectId]), null, onError)
  const assigned = useProjectRead(useCallback(signal => apis.projects.list({ pageSize: 100 }, signal), [apis.projects]), null, onError)
  const list = useProjectRead(useCallback(signal => apis.rfqs.buyerList(projectId, page, signal), [apis.rfqs, projectId, page]), null, onError, revision)
  const name = project.data?.project?.name ?? project.data?.name
  usePageTrail([{ workspace: true }, { label: t('Projects'), href: '/projects' }, { label: name ?? t('Project'), href: `/projects/${projectId}` }, { label: t('RFQ Management') }])
  const rows = list.data?.data ?? []
  const shown = status === 'ALL' ? rows : rows.filter(row => row.status === status)
  const counts = Object.fromEntries(statusFilters.map(value => [value, value === 'ALL' ? rows.length : rows.filter(row => row.status === value).length]))

  return <div className="aw-page">
    <TopbarActions>
      {list.data?.canCreate && <LinkButton href={`/projects/${projectId}/rfqs/new`} variant="primary" icon="add">{t('Build RFQ')}</LinkButton>}
    </TopbarActions>
    <Masthead titleId="po-rfqs-title" eyebrow={t('Sourcing events')} title={t('RFQ Management Workspace')} wide
      lede={t('Draft, issue and monitor requests for quotation for one Project. Supplier invitations and quotations follow their own lifecycles.')}
      badge={name && <Pill tone="primary"><bdi>{name}</bdi></Pill>}>
      {assigned.data && assigned.data.data.length > 1 && <div className="aw-field aw-field--inline"><label htmlFor={switchId}>{t('Project')}</label>
        <select id={switchId} value={projectId} onChange={event => navigate(`/projects/${event.target.value}/rfqs`)}>
          {!assigned.data.data.some(row => row.projectId === projectId) && <option value={projectId}>{name ?? projectId}</option>}
          {assigned.data.data.map(row => <option key={row.projectId} value={row.projectId}>{row.name}</option>)}</select></div>}
    </Masthead>
    {list.status === 'loading' && <Loading label={t('RFQs')} />}
    {list.status === 'error' && <Failure error={list.error} onRetry={list.reload} />}
    {list.data && <>
      {list.data.canCreate === false && <Notice tone="info">{t('New RFQ drafts are unavailable for this Project.')}</Notice>}
      <div className="aw-toolbar"><Chips label={t('Filter by RFQ status')} value={status} onChange={setStatus}
        options={statusFilters.map(value => ({ value, label: value === 'ALL' ? t('All on this page') : t(rfqLabels[value]), count: counts[value] }))} />
        <span className="aw-small aw-muted">{t('{count} RFQs in this Project', { count: formatNumber(list.data.page.totalItems) })}</span></div>
      <div className="pcw-workspace">
        <div className="sw-stack">
          {!rows.length ? <Empty title={t('This Project has no RFQs.')} icon="requestQuote">
            {list.data.canCreate && <LinkButton href={`/projects/${projectId}/rfqs/new`} variant="primary" icon="add">{t('Build RFQ')}</LinkButton>}</Empty>
            : <div className="pcw-board">{boardColumns(shown).map(([key, items]) => <section key={key} className="pcw-column" aria-labelledby={`po-col-${key}`}>
              <header className="pcw-column__head"><h2 id={`po-col-${key}`} className="aw-label">{t(rfqLabels[key])}</h2><span className="aw-mono aw-small">{items.length}</span></header>
              {items.length ? <ul className="pcw-column__list">{items.map(row => <li key={row.rfqId}>
                <button type="button" className="pcw-ticket" aria-pressed={selected === row.rfqId} onClick={() => setSelected(row.rfqId)}>
                  <span className="pcw-ticket__title"><bdi>{row.title}</bdi></span>
                  <span className="aw-mono aw-small">{row.currencyCode}</span>
                  <DeadlineTag deadline={row.submissionDeadline} />
                </button></li>)}</ul> : <p className="aw-small aw-muted">{t('None on this page.')}</p>}
            </section>)}</div>}
          <Pager page={list.data.page} onPage={setPage} label={t('RFQ pages')} />
        </div>
        {selected ? <RfqInspector key={selected} apis={apis} rfqId={selected} seed={seed?.rfq.rfqId === selected ? seed : null} onError={onError}
          onChanged={() => setRevision(value => value + 1)} onClose={() => setSelected(null)} />
          : <aside className="pcw-inspector"><Empty title={t('Select an RFQ to inspect it.')} message={t('Its lines, invited suppliers, quotations and available actions appear here.')} icon="visibility" /></aside>}
      </div>
    </>}
  </div>
}

function RfqInspector({ apis, rfqId, seed, onError, onChanged, onClose }) {
  const [confirm, setConfirm] = useState(null)
  const write = useProjectWrite()
  const read = useProjectRead(useCallback(signal => apis.rfqs.buyerDetail(rfqId, signal), [apis.rfqs, rfqId]), seed, onError)
  const rfq = read.data?.rfq
  const rfqStatus = rfq?.status
  const quotes = useProjectRead(useCallback(signal => rfqStatus && rfqStatus !== 'DRAFT' ? apis.quotations.buyerList(rfqId, 1, signal) : Promise.resolve(null),
    [apis.quotations, rfqId, rfqStatus]), null, onError)

  async function transition(command) {
    const result = await write.run(signal => apis.rfqs.transition(rfqId, command, read.data.etag, signal))
    setConfirm(null)
    if (result.ok) { read.replace(result.value); onChanged() }
    else if (result.error && [401, 403, 404].includes(result.error.status)) read.fail(result.error)
  }

  return <aside className="pcw-inspector" aria-labelledby="po-inspector-title">
    <header className="aw-card__header"><div><p className="aw-label">{t('RFQ inspector')}</p><h2 id="po-inspector-title">{rfq ? <bdi>{rfq.title}</bdi> : t('RFQ details')}</h2></div>
      <button type="button" className="aw-icon-btn" onClick={onClose} aria-label={t('Close inspector')}><Symbol name="close" size={18} /></button></header>
    {read.status === 'loading' && <Loading label={t('RFQ details')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {rfq && <>
      <div className="pcw-row__meta"><Pill tone={rfqTones[rfq.status]}>{t(rfqLabels[rfq.status])}</Pill><Pill tone="neutral" mono>{rfq.currencyCode}</Pill></div>
      <DeadlineTag deadline={rfq.submissionDeadline} />
      <p className="aw-small aw-muted">{t('Created')} <Instant value={rfq.createdAt} /></p>
      {write.error && <Notice tone="error" action={<button type="button" className="aw-btn aw-btn--secondary aw-btn--small" onClick={() => { write.clear(); read.reload() }}>{t('Reload latest RFQ')}</button>}>{t(write.error.message)}</Notice>}
      <div className="pcw-inspector__actions">
        {rfq.canEdit && <LinkButton href={`/rfqs/${rfq.rfqId}/edit`} icon="edit">{t('Edit draft')}</LinkButton>}
        {rfq.canIssue && <button type="button" className="aw-btn aw-btn--primary" disabled={write.pending} onClick={() => { write.clear(); setConfirm('issue') }}><Symbol name="taskAlt" size={16} /><span>{t('Issue RFQ')}</span></button>}
        {rfq.status === 'ISSUED' && <LinkButton href={`/rfqs/${rfq.rfqId}/quotation-comparison`} variant="accent" icon="formatListBulleted">{t('Compare quotations')}</LinkButton>}
        {rfq.canCancel && <button type="button" className="aw-btn aw-btn--danger-outline" disabled={write.pending} onClick={() => { write.clear(); setConfirm('cancel') }}><span>{t('Cancel RFQ')}</span></button>}
        <LinkButton href={newConversationPath('RFQ', rfq.rfqId)} icon="forum">{t('Start conversation')}</LinkButton>
      </div>
      <section aria-labelledby="po-inspector-lines"><h3 id="po-inspector-lines" className="aw-section-title">{t('Requested materials')}</h3>
        {!rfq.items.length ? <p className="aw-muted">{t('No materials selected.')}</p> : <ul className="pcw-rows">{rfq.items.map(item => <li key={item.rfqItemId} className="pcw-row">
          <span className="pcw-row__text"><strong><bdi>{item.materialName}</bdi></strong>
            {item.specification && <span className="aw-small aw-muted"><bdi>{item.specification}</bdi></span>}
            <span className="aw-small">{t('Sources')}: {rfq.sources.filter(source => source.rfqItemId === item.rfqItemId).map(source =>
              <a key={source.materialRequestItemId} className="aw-text-link" href={`/material-requests/${source.materialRequestId}`} onClick={followLink}>{source.materialRequestId.slice(0, 8)} · {source.allocatedQuantity}</a>)}</span>
            {item.requiredDeliveryDate && <span className="aw-small aw-muted">{t('Required delivery')} <Day value={item.requiredDeliveryDate} /></span>}</span>
          <Quantity value={item.requestedQuantity} unit={item.unit} /></li>)}</ul>}
      </section>
      <section aria-labelledby="po-inspector-suppliers"><h3 id="po-inspector-suppliers" className="aw-section-title">{t('Invited suppliers')}</h3>
        {!rfq.suppliers.length ? <p className="aw-muted">{t('No suppliers selected.')}</p> : <ul className="pcw-rows">{rfq.suppliers.map(row => <li key={row.supplierId} className="pcw-row">
          <span className="pcw-row__main"><span className="aw-strong"><bdi>{row.companyName}</bdi></span></span>
          <Pill tone={invitationTones[row.status] ?? 'neutral'}>{t(invitationLabels[row.status] ?? row.status)}</Pill></li>)}</ul>}
        <p className="aw-small aw-muted">{t('Invitation status is separate from the RFQ status and from any quotation.')}</p>
      </section>
      {rfq.status !== 'DRAFT' && <section aria-labelledby="po-inspector-quotes"><h3 id="po-inspector-quotes" className="aw-section-title">{t('Submitted quotations')}</h3>
        {quotes.status === 'loading' && <Loading label={t('quotations')} />}
        {quotes.status === 'error' && <Failure error={quotes.error} onRetry={quotes.reload} />}
        {quotes.data && (quotes.data.data.length ? <>
          <p className="aw-small">{t('{count} submitted quotations', { count: formatNumber(quotes.data.page.totalItems) })}</p>
          <ul className="pcw-rows">{quotes.data.data.map(row => <li key={row.quotationId} className="pcw-row">
            <a className="aw-text-link" href={`/quotations/${row.quotationId}`} onClick={followLink}><bdi>{row.supplierName}</bdi></a>
            <span className="aw-small aw-muted">{t('{count} offered lines', { count: row.itemCount })} · <Instant value={row.submittedAt} /></span></li>)}</ul>
        </> : <p className="aw-muted">{t('No submitted quotations.')}</p>)}
      </section>}
    </>}
    {confirm && <Dialog tone={confirm === 'cancel' ? 'danger' : 'neutral'} busy={write.pending} title={confirm === 'issue' ? t('Issue this RFQ?') : t('Cancel this RFQ?')} onCancel={() => setConfirm(null)}
      actions={<><button type="button" className={`aw-btn ${confirm === 'cancel' ? 'aw-btn--danger' : 'aw-btn--primary'}`} disabled={write.pending} onClick={() => transition(confirm)}>
        {write.pending ? t('Saving…') : confirm === 'issue' ? t('Confirm issue') : t('Confirm cancellation')}</button>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setConfirm(null)}>{t('Keep current state')}</button></>}>
      <p>{confirm === 'issue' ? t('Issuing claims the selected quantities and gives the selected suppliers access to the RFQ.') : t('Cancelling removes supplier access and releases effective allocations.')}</p>
    </Dialog>}
  </aside>
}
