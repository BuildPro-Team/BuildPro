import { useCallback, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { MaterialPhoto } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Chips, Day, Empty, Failure, LinkButton, Loading, Masthead, Notice, Pager, Pill } from '../manager-workspace/ManagerKit.jsx'
import { DeadlineTag, Quantity } from '../procurement-workspace/ProcurementKit.jsx'
import { deadlineState } from '../procurement-workspace/procurementModel.js'

const filters = ['ALL', 'OPEN', 'SOON', 'PASSED']
const filterLabels = { ALL: 'All on this page', OPEN: 'Open', SOON: 'Closing soon', PASSED: 'Deadline passed' }

/** Response status of the supplier's own quotation for an invitation, from the quotation workspace contract. */
function responseOf(workspace) {
  if (!workspace) return { key: 'UNKNOWN', label: 'Response status unavailable', tone: 'neutral' }
  if (workspace.quotationId && !workspace.canCreate) return { key: 'STARTED', label: 'Quotation on file', tone: 'info' }
  if (workspace.canCreate) return { key: 'NONE', label: 'No quotation yet', tone: 'accent' }
  return { key: 'CLOSED', label: 'Responses closed', tone: 'neutral' }
}

/** SU-04 · RFQ Invitations: only RFQs the server returns for your supplier organization. */
export function InvitationDirectory({ apis, onError }) {
  const [page, setPage] = useState(1); const [filter, setFilter] = useState('ALL')
  usePageTrail([{ workspace: true }, { label: t('RFQ Invitations') }])
  const list = useProjectRead(useCallback(async signal => {
    const result = await apis.rfqs.supplierList(page, signal)
    const responses = await Promise.all(result.data.map(row => apis.quotations.workspace(row.rfqId, signal).catch(error => {
      if (signal.aborted || error.status === 401) throw error
      return null
    })))
    return { ...result, loadedAt: Date.now(), data: result.data.map((row, index) => ({ ...row, response: responseOf(responses[index]) })) }
  }, [apis.rfqs, apis.quotations, page]), null, onError)
  const now = list.data?.loadedAt ?? 0
  const rows = (list.data?.data ?? []).map(row => ({ ...row, deadline: deadlineState(row.submissionDeadline, now).state }))
  const shown = filter === 'ALL' ? rows : rows.filter(row => row.deadline === filter)
  const counts = Object.fromEntries(filters.map(value => [value, value === 'ALL' ? rows.length : rows.filter(row => row.deadline === value).length]))

  return <div className="aw-page">
    <Masthead titleId="su-invitations-title" eyebrow={t('Sourcing opportunities')} title={t('RFQ Invitations')} wide
      lede={t('Issued RFQs your organization is invited to. Respond with one quotation per invitation before its deadline.')}
      badge={list.data && <Pill tone="info">{t('{count} invitations', { count: formatNumber(list.data.page.totalItems) })}</Pill>} />
    {list.status === 'loading' && <Loading label={t('RFQ invitations')} />}
    {list.status === 'error' && <Failure error={list.error} onRetry={list.reload} />}
    {list.data && <>
      <div className="aw-toolbar"><Chips label={t('Filter by deadline')} value={filter} onChange={setFilter}
        options={filters.map(value => ({ value, label: t(filterLabels[value]), count: counts[value] }))} /></div>
      {!rows.length ? <Empty title={t('You have no RFQ invitations.')} icon="requestQuote" />
        : !shown.length ? <Empty title={t('No invitations on this page match the filter.')} icon="requestQuote" />
        : <ul className="pcw-rows" aria-label={t('RFQ invitations')}>{shown.map(row => <li key={row.rfqId} className="pcw-row">
          <span className="pcw-row__text aw-grow"><strong><bdi>{row.title}</bdi></strong>
            <span className="pcw-row__meta"><Pill tone="neutral" mono>{row.currencyCode}</Pill><Pill tone={row.response.tone}>{t(row.response.label)}</Pill></span>
            <DeadlineTag deadline={row.submissionDeadline} now={now} /></span>
          <div className="aw-actions">
            <LinkButton href={`/supplier/rfqs/${row.rfqId}`} icon="visibility" label={t('Open RFQ details for {title}', { title: row.title })}>{t('RFQ details')}</LinkButton>
            {row.deadline !== 'PASSED' && row.response.key !== 'CLOSED' && <LinkButton href={`/supplier/rfqs/${row.rfqId}/quotations`} variant="primary" icon="requestQuote"
              label={t('Open the quotation for {title}', { title: row.title })}>{row.response.key === 'NONE' ? t('Prepare quotation') : t('Open quotation')}</LinkButton>}
          </div></li>)}</ul>}
      <p className="aw-small aw-muted">{t('Deadline filters apply to the invitations on this page.')}</p>
      <Pager page={list.data.page} onPage={setPage} label={t('Invitation pages')} />
    </>}
  </div>
}

/**
 * SU-05 (no Stitch design was supplied) · RFQ Details adapted from the existing supplier RFQ detail contract,
 * styled with the shared architectural components and linked to the invitation list and the quotation builder.
 */
export function InvitationDetail({ apis, rfqId, onError }) {
  const read = useProjectRead(useCallback(async signal => {
    const [rfq, workspace] = await Promise.all([apis.rfqs.supplierDetail(rfqId, signal), apis.quotations.workspace(rfqId, signal).catch(error => {
      if (signal.aborted || error.status === 401) throw error
      return null
    })])
    return { rfq, workspace }
  }, [apis.rfqs, apis.quotations, rfqId]), null, onError)
  usePageTrail([{ workspace: true }, { label: t('RFQ Invitations'), href: '/supplier/rfqs' }, { label: read.data?.rfq.title ?? t('RFQ details') }])
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('RFQ details')} /></div>
  if (read.status === 'error') return <div className="aw-page"><LinkButton href="/supplier/rfqs" icon="arrowBack">{t('Back to RFQ invitations')}</LinkButton><Failure error={read.error} onRetry={read.reload} /></div>
  const { rfq, workspace } = read.data
  const response = responseOf(workspace)
  const open = deadlineState(rfq.submissionDeadline).state !== 'PASSED'
  return <div className="aw-page">
    <TopbarActions><LinkButton href="/supplier/rfqs" icon="arrowBack">{t('Back to RFQ invitations')}</LinkButton></TopbarActions>
    <Masthead titleId="su-rfq-title" eyebrow={t('RFQ details')} title={<bdi>{rfq.title}</bdi>} wide
      lede={t('Requested materials and quantities for this invitation. Prices are quoted in the RFQ currency.')}
      badge={<span className="pcw-row__meta"><Pill tone="success">{t('Issued')}</Pill><Pill tone="neutral" mono>{rfq.currencyCode}</Pill><Pill tone={response.tone}>{t(response.label)}</Pill></span>}>
      <DeadlineTag deadline={rfq.submissionDeadline} />
      {open && response.key !== 'CLOSED' && <div className="aw-actions"><LinkButton href={`/supplier/rfqs/${rfq.rfqId}/quotations`} variant="primary" icon="requestQuote">
        {response.key === 'NONE' ? t('Prepare quotation') : t('Open quotation')}</LinkButton></div>}
    </Masthead>
    {!open && <Notice tone="info">{t('The response deadline has passed. Existing quotations stay available as read-only history.')}</Notice>}
    {workspace?.quotationId && <Notice tone="info" action={<LinkButton href={`/supplier/rfqs/${rfq.rfqId}/quotations`}>{t('Open quotation')}</LinkButton>}>{t('Your organization already has a quotation for this invitation.')}</Notice>}
    <section className="aw-card aw-card--pad" aria-labelledby="su-rfq-lines">
      <header className="aw-card__header"><div><h2 id="su-rfq-lines">{t('Requested materials')}</h2>
        <p className="aw-small aw-muted">{t('{count} lines', { count: rfq.items.length })}</p></div></header>
      {!rfq.items.length ? <p className="aw-muted">{t('No materials selected.')}</p> : <ul className="pcw-rows">{rfq.items.map(item => <li key={item.rfqItemId} className="pcw-row">
        <span className="pcw-row__main"><span className="pcw-thumb"><MaterialPhoto name={item.materialName} sizes="56px" /></span>
          <span className="pcw-row__text"><strong><bdi>{item.materialName}</bdi></strong>
            {item.specification && <span className="aw-small aw-muted"><bdi>{item.specification}</bdi></span>}
            {item.requiredDeliveryDate && <span className="aw-small">{t('Required delivery')} <Day value={item.requiredDeliveryDate} /></span>}</span></span>
        <Quantity value={item.requestedQuantity} unit={item.unit} /></li>)}</ul>}
    </section>
    <p className="aw-small aw-muted"><Symbol name="lock" size={14} /> {t('Other suppliers and their quotations are never shown to you.')}{' '}
      <a className="aw-text-link" href="/supplier/rfqs" onClick={followLink}>{t('All RFQ invitations')}</a></p>
  </div>
}
