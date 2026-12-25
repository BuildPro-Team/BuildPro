import { useCallback, useId, useMemo, useState } from 'react'
import { navigate } from '../../app/navigation.js'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { supplierMessage } from '../supplier-catalog/supplierApi.js'
import { projectIdPattern } from '../project-management/projectValidation.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { MaterialPhoto } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Day, Dialog, Empty, Failure, LinkButton, Loading, Masthead, Notice, Pager, Pill } from '../manager-workspace/ManagerKit.jsx'
import { DecimalField, Quantity, StageRail } from './ProcurementKit.jsx'
import { allocationIssues, canShip, quantityMessages } from './procurementModel.js'

const currencies = ['ILS', 'JOD', 'USD', 'EUR']
const limits = { sources: 200, suppliers: 100 }
const isFuture = date => Number.isFinite(+date) && +date > Date.now()
function localValue(timestamp) {
  if (!timestamp) return ''
  const time = new Date(timestamp)
  return new Date(time.getTime() - time.getTimezoneOffset() * 60000).toISOString().slice(0, 19)
}
function selections(rfq) {
  const lines = new Map(rfq?.items.map(item => [item.rfqItemId, item]))
  return Object.fromEntries((rfq?.sources ?? []).map(source => {
    const line = lines.get(source.rfqItemId)
    return [source.materialRequestItemId, { materialRequestItemId: source.materialRequestItemId, materialRequestId: source.materialRequestId,
      materialName: line?.materialName, unit: line?.unit, specification: line?.specification, quantity: source.allocatedQuantity, limit: null }]
  }))
}

/** PO-06 · RFQ Builder & Approved Demand: compose approved demand, choose suppliers, review and save or issue. */
export function RfqBuilder({ apis, projectId, rfqId, onError }) {
  const existing = useProjectRead(useCallback(signal => rfqId ? apis.rfqs.buyerDetail(rfqId, signal) : Promise.resolve(null), [apis.rfqs, rfqId]), null, onError)
  if (existing.status === 'loading') return <div className="aw-page"><Loading label={t('RFQ details')} /></div>
  if (existing.status === 'error') return <div className="aw-page"><LinkButton href="/projects" icon="arrowBack">{t('Back to Projects')}</LinkButton><Failure error={existing.error} onRetry={existing.reload} /></div>
  const draft = existing.data
  if (draft && !draft.rfq.canEdit) return <div className="aw-page"><Notice tone="warning" action={<LinkButton href={`/rfqs/${draft.rfq.rfqId}`}>{t('Open in RFQ workspace')}</LinkButton>}>
    {t('Only draft RFQs can be edited. This RFQ is no longer a draft.')}</Notice></div>
  const state = !draft ? history.state?.inviteSupplier : null
  const invite = state && typeof state.supplierId === 'string' && projectIdPattern.test(state.supplierId) && typeof state.companyName === 'string' ? state : null
  return <Builder apis={apis} projectId={draft?.rfq.projectId ?? projectId} initial={draft} invite={invite} onError={onError} />
}

function Builder({ apis, projectId, initial, invite, onError }) {
  const [stage, setStage] = useState(0)
  const [saved, setSaved] = useState(initial)
  const [title, setTitle] = useState(initial?.rfq.title ?? ''); const [currency, setCurrency] = useState(initial?.rfq.currencyCode ?? '')
  const [deadline, setDeadline] = useState(localValue(initial?.rfq.submissionDeadline))
  const [selected, setSelected] = useState(() => selections(initial?.rfq))
  const [invites, setInvites] = useState(() => Object.fromEntries([...(initial?.rfq.suppliers ?? []), ...(invite ? [invite] : [])].map(row => [row.supplierId, { supplierId: row.supplierId, companyName: row.companyName }])))
  const [demandPage, setDemandPage] = useState(1); const [supplierPage, setSupplierPage] = useState(1); const [searchDraft, setSearchDraft] = useState(''); const [search, setSearch] = useState('')
  const [formError, setFormError] = useState(''); const [notice, setNotice] = useState(null); const [changed, setChanged] = useState(false); const [confirmIssue, setConfirmIssue] = useState(false); const [showErrors, setShowErrors] = useState(false)
  const [confirmReload, setConfirmReload] = useState(false)
  const write = useProjectWrite()
  const ids = { title: useId(), currency: useId(), deadline: useId(), list: useId(), search: useId() }
  const project = useProjectRead(useCallback(signal => apis.projects.detail(projectId, signal), [apis.projects, projectId]), null, onError)
  const demand = useProjectRead(useCallback(signal => apis.rfqs.demand(projectId, demandPage, signal), [apis.rfqs, projectId, demandPage]), null, onError)
  const suppliers = useProjectRead(useCallback(signal => apis.suppliers.directory({ search, page: supplierPage, pageSize: 12 }, signal)
    .catch(error => { throw Object.assign(new Error(supplierMessage(error)), { status: error.status }) }), [apis.suppliers, search, supplierPage]), null, onError)
  const name = project.data?.project.name
  usePageTrail([{ workspace: true }, { label: t('Projects'), href: '/projects' }, { label: name ?? t('Project'), href: `/projects/${projectId}/rfqs` }, { label: saved ? t('Edit RFQ draft') : t('RFQ Builder') }])
  const demandById = useMemo(() => Object.fromEntries((demand.data?.data ?? []).map(row => [row.materialRequestItemId, row])), [demand.data])
  const issues = allocationIssues(selected, demandById)
  const lines = Object.values(selected); const chosen = Object.values(invites)
  const dirty = () => { setNotice(null); setChanged(true); write.clear() }

  function toggleLine(row) {
    dirty()
    setSelected(previous => {
      const next = { ...previous }
      if (next[row.materialRequestItemId]) delete next[row.materialRequestItemId]
      else next[row.materialRequestItemId] = { ...row, quantity: row.availableQuantity, limit: row.availableQuantity }
      return next
    })
  }
  const setQuantity = (key, quantity) => { dirty(); setSelected(previous => ({ ...previous, [key]: { ...previous[key], quantity } })) }
  function toggleSupplier(row) {
    dirty()
    setInvites(previous => { const next = { ...previous }; if (next[row.supplierId]) delete next[row.supplierId]; else next[row.supplierId] = { supplierId: row.supplierId, companyName: row.companyName }; return next })
  }

  function body() {
    const date = new Date(deadline)
    if (!title.trim()) return 'Enter a title.'
    if (!/^[A-Z]{3}$/u.test(currency)) return 'Enter a three-letter ISO 4217 currency code.'
    if (!isFuture(date)) return 'Choose a future response deadline.'
    if (lines.length > limits.sources || chosen.length > limits.suppliers) return 'Choose up to 200 source lines and 100 suppliers.'
    if (Object.keys(issues).length) return 'Enter a positive quantity with up to three decimal places for each selected line.'
    return { title: title.trim(), currencyCode: currency,
      submissionDeadline: saved && deadline === localValue(saved.rfq.submissionDeadline) ? saved.rfq.submissionDeadline : date.toISOString(),
      sources: lines.map(row => ({ materialRequestItemId: row.materialRequestItemId, allocatedQuantity: row.quantity.trim() })), supplierIds: chosen.map(row => row.supplierId) }
  }

  async function save() {
    setShowErrors(true)
    const payload = body()
    if (typeof payload === 'string') { setFormError(payload); return null }
    setFormError(''); setNotice(null)
    const result = await write.run(signal => saved ? apis.rfqs.replace(saved.rfq.rfqId, payload, saved.etag, signal) : apis.rfqs.create(projectId, payload, signal))
    if (result.ok) { setSaved(result.value); setChanged(false); setNotice({ tone: 'success', text: t('Draft saved. Issue it when the package is complete.') }) }
    return result.ok ? result.value : null
  }

  async function issue() {
    const current = saved
    const result = await write.run(signal => apis.rfqs.transition(current.rfq.rfqId, 'issue', current.etag, signal))
    setConfirmIssue(false)
    if (result.ok) navigate(`/rfqs/${current.rfq.rfqId}`)
    else if (result.error) setNotice({ tone: 'error', text: t('The draft is saved, but it was not issued: {reason}', { reason: t(result.error.message) }) })
  }

  async function reload() {
    if (!saved) return
    const result = await write.run(signal => apis.rfqs.buyerDetail(saved.rfq.rfqId, signal))
    setConfirmReload(false)
    if (!result.ok) return
    const { rfq } = result.value
    if (!rfq.canEdit) { navigate(`/rfqs/${rfq.rfqId}`); return }
    setSaved(result.value)
    setTitle(rfq.title); setCurrency(rfq.currencyCode); setDeadline(localValue(rfq.submissionDeadline))
    setSelected(selections(rfq)); setInvites(Object.fromEntries(rfq.suppliers.map(row => [row.supplierId, row])))
    setChanged(false); setShowErrors(false); setFormError(''); setNotice(null)
    demand.reload(); suppliers.reload()
  }

  const stages = [
    { key: 'demand', title: t('Approved demand'), hint: t('{count} lines selected', { count: lines.length }) },
    { key: 'suppliers', title: t('Eligible suppliers'), hint: t('{count} suppliers selected', { count: chosen.length }) },
    { key: 'review', title: t('Review & save'), hint: saved ? t('Draft saved') : t('Not saved yet') },
  ]
  const completeForIssue = saved && saved.rfq.canIssue && saved.rfq.sources.length > 0 && saved.rfq.suppliers.length > 0

  return <div className="aw-page">
    <TopbarActions><LinkButton href={saved ? `/rfqs/${saved.rfq.rfqId}` : `/projects/${projectId}/rfqs`} icon="arrowBack">{t('Back to RFQ workspace')}</LinkButton></TopbarActions>
    <Masthead titleId="po-builder-title" eyebrow={t('Sourcing package')} title={t('RFQ Builder & Approved Demand')} wide
      lede={t('Compose approved material demand from this Project, choose active suppliers to invite, then review and save the draft. Issuing is a separate, confirmed step.')}
      badge={name && <Pill tone="primary"><bdi>{name}</bdi></Pill>} />
    <StageRail label={t('RFQ builder stages')} stages={stages} current={stage} onSelect={setStage} />
    {notice && <Notice tone={notice.tone}>{notice.text}</Notice>}
    {write.error && <Notice tone="error" action={saved && <button type="button" className="aw-btn aw-btn--secondary aw-btn--small" disabled={write.pending} onClick={() => setConfirmReload(true)}>{t('Reload latest RFQ')}</button>}>{t(write.error.message)}</Notice>}
    <div className="pcw-layout">
      <div className="sw-stack">
        {stage === 0 && <section className="aw-card aw-card--pad" aria-labelledby="po-demand-title">
          <header className="aw-card__header"><div><h2 id="po-demand-title">{t('Approved Project Material Demand')}</h2>
            <p className="aw-small aw-muted">{t('Only approved request lines from this Project appear. Available quantities exclude demand already claimed by issued RFQs.')}</p></div></header>
          {demand.status === 'loading' && <Loading label={t('approved demand')} />}
          {demand.status === 'error' && <Failure error={demand.error} onRetry={demand.reload} />}
          {demand.data && (demand.data.data.length ? <ul className="pcw-rows">{demand.data.data.map(row => {
            const picked = selected[row.materialRequestItemId]; const open = canShip({ availableToShip: row.availableQuantity })
            return <li key={row.materialRequestItemId} className={`pcw-row${picked ? ' pcw-row--selected' : ''}${!open && !picked ? ' pcw-row--muted' : ''}`}>
              <span className="pcw-row__main"><span className="pcw-thumb"><MaterialPhoto name={row.materialName} sizes="56px" /></span>
                <span className="pcw-row__text"><strong><bdi>{row.materialName}</bdi></strong>
                  <span className="aw-small aw-muted">{t('Request')} <span className="aw-mono">{row.materialRequestId.slice(0, 8)}</span>{row.specification && <> · <bdi>{row.specification}</bdi></>}</span>
                  <span className="aw-small">{t('Available')} <Quantity value={row.availableQuantity} unit={row.unit} /> · {t('Approved')} <Quantity value={row.approvedQuantity} unit={row.unit} />
                    {row.requiredDeliveryDate && <> · {t('Required')} <Day value={row.requiredDeliveryDate} /></>}</span></span></span>
              <button type="button" className={`aw-btn aw-btn--small ${picked ? 'aw-btn--secondary' : 'aw-btn--primary'}`} disabled={!picked && (!open || lines.length >= limits.sources)}
                aria-pressed={Boolean(picked)} onClick={() => toggleLine(row)} aria-label={picked ? t('Remove {name} from request {request}', { name: row.materialName, request: row.materialRequestId.slice(0, 8) }) : t('Add {name} from request {request}', { name: row.materialName, request: row.materialRequestId.slice(0, 8) })}>
                {picked ? t('Remove') : open ? t('Add to package') : t('Fully allocated')}</button>
            </li>
          })}</ul> : <Empty title={t('No approved Material Request items.')} message={t('Approved demand appears here once Material Requests in this Project are approved.')} icon="inventory2" />)}
          {demand.data && <Pager page={demand.data.page} onPage={setDemandPage} label={t('Approved demand')} />}
        </section>}
        {stage === 0 && lines.length > 0 && <section className="aw-card aw-card--pad" aria-labelledby="po-alloc-title">
          <header className="aw-card__header"><div><h2 id="po-alloc-title">{t('Allocated quantities')}</h2>
            <p className="aw-small aw-muted">{t('Each request line can be allocated once, up to its available quantity, with at most three decimal places.')}</p></div></header>
          <ul className="pcw-rows">{lines.map(row => <li key={row.materialRequestItemId} className="pcw-row">
            <span className="pcw-row__text"><strong><bdi>{row.materialName ?? t('Approved demand')}</bdi></strong>
              <span className="aw-small aw-muted">{t('Request')} <span className="aw-mono">{row.materialRequestId.slice(0, 8)}</span>
                {(demandById[row.materialRequestItemId]?.availableQuantity ?? row.limit) && <> · {t('Limit')} <Quantity value={demandById[row.materialRequestItemId]?.availableQuantity ?? row.limit} unit={row.unit} /></>}</span></span>
            <div className="pcw-row__fields">
              <DecimalField label={t('Quantity ({unit})', { unit: row.unit ?? '' })} value={row.quantity} disabled={write.pending}
                error={showErrors || issues[row.materialRequestItemId] === 'LIMIT' ? quantityMessages[issues[row.materialRequestItemId]] : undefined}
                onChange={value => setQuantity(row.materialRequestItemId, value)} />
              <button type="button" className="aw-text-btn aw-text-btn--danger" onClick={() => toggleLine(row)} aria-label={t('Remove {name} from request {request}', { name: row.materialName ?? t('Approved demand'), request: row.materialRequestId.slice(0, 8) })}>{t('Remove')}</button>
            </div></li>)}</ul>
        </section>}
        {stage === 1 && <section className="aw-card aw-card--pad" aria-labelledby="po-supplier-title">
          <header className="aw-card__header"><div><h2 id="po-supplier-title">{t('Eligible Active Suppliers')}</h2>
            <p className="aw-small aw-muted">{t('The directory lists active supplier profiles. Invitations are sent only when the RFQ is issued.')}</p></div></header>
          <form className="aw-search aw-search--block" role="search" onSubmit={event => { event.preventDefault(); setSearch(searchDraft.trim()); setSupplierPage(1) }}>
            <label htmlFor={ids.search} className="sr-only">{t('Search suppliers')}</label><Symbol name="search" size={18} />
            <input id={ids.search} type="search" value={searchDraft} maxLength={200} placeholder={t('Search suppliers…')} onChange={event => setSearchDraft(event.target.value)} />
            <button type="submit" className="aw-btn aw-btn--secondary aw-btn--small">{t('Search')}</button></form>
          {suppliers.status === 'loading' && <Loading label={t('suppliers')} />}
          {suppliers.status === 'error' && <Failure error={suppliers.error} onRetry={suppliers.reload} />}
          {suppliers.data && (suppliers.data.data.length ? <ul className="pcw-rows">{suppliers.data.data.map(row => <li key={row.supplierId} className={`pcw-row${invites[row.supplierId] ? ' pcw-row--selected' : ''}`}>
            <span className="pcw-row__main"><Symbol name="storefront" size={18} /><span className="aw-strong"><bdi>{row.companyName}</bdi></span></span>
            <button type="button" className={`aw-btn aw-btn--small ${invites[row.supplierId] ? 'aw-btn--secondary' : 'aw-btn--primary'}`} aria-pressed={Boolean(invites[row.supplierId])}
              disabled={!invites[row.supplierId] && chosen.length >= limits.suppliers} onClick={() => toggleSupplier(row)}
              aria-label={invites[row.supplierId] ? t('Remove {name}', { name: row.companyName }) : t('Invite {name}', { name: row.companyName })}>{invites[row.supplierId] ? t('Remove') : t('Invite')}</button></li>)}</ul>
            : <Empty title={t('No active suppliers match.')} icon="storefront" />)}
          {suppliers.data && <Pager page={suppliers.data.page} onPage={setSupplierPage} label={t('Suppliers')} />}
        </section>}
        {stage === 2 && <section className="aw-card aw-card--pad" aria-labelledby="po-terms-title">
          <header className="aw-card__header"><div><h2 id="po-terms-title">{t('RFQ terms')}</h2>
            <p className="aw-small aw-muted">{t('The currency is locked when the RFQ is issued. Suppliers respond until the deadline.')}</p></div></header>
          <div className="aw-form">
            <div className="aw-field"><label htmlFor={ids.title}>{t('Title')}</label><input id={ids.title} value={title} maxLength={160} disabled={write.pending} onChange={event => { dirty(); setTitle(event.target.value) }} /></div>
            <div className="aw-form__row">
              <div className="aw-field"><label htmlFor={ids.currency}>{t('Currency (ISO 4217)')}</label>
                <input id={ids.currency} value={currency} list={ids.list} maxLength={3} disabled={write.pending} onChange={event => { dirty(); setCurrency(event.target.value.toUpperCase()) }} />
                <datalist id={ids.list}>{currencies.map(code => <option key={code} value={code} />)}</datalist></div>
              <div className="aw-field"><label htmlFor={ids.deadline}>{t('Response deadline (local time)')}</label>
                <input id={ids.deadline} type="datetime-local" step="1" value={deadline} disabled={write.pending} onChange={event => { dirty(); setDeadline(event.target.value) }} /></div>
            </div>
          </div>
          {formError && <Notice tone="error">{t(formError)}</Notice>}
        </section>}
        <div className="aw-actions">
          {stage > 0 && <button type="button" className="aw-btn aw-btn--secondary" onClick={() => setStage(stage - 1)}><Symbol name="arrowBack" size={16} /><span>{t('Previous stage')}</span></button>}
          {stage < 2 && <button type="button" className="aw-btn aw-btn--primary" onClick={() => setStage(stage + 1)}><span>{t('Next stage')}</span><Symbol name="arrowForward" size={16} /></button>}
          {stage === 2 && <button type="button" className="aw-btn aw-btn--primary" disabled={write.pending} onClick={save}>{write.pending ? t('Saving…') : t('Save draft')}</button>}
          {stage === 2 && saved && <button type="button" className="aw-btn aw-btn--accent" disabled={write.pending || !completeForIssue || changed}
            onClick={() => { write.clear(); setConfirmIssue(true) }}><Symbol name="taskAlt" size={16} /><span>{t('Issue RFQ')}</span></button>}
        </div>
        {stage === 2 && saved && changed && <p className="aw-small aw-muted">{t('You have unsaved changes. Save the draft before issuing it.')}</p>}
        {stage === 2 && saved && !completeForIssue && <p className="aw-small aw-muted">{t('Save a draft with at least one approved line and one supplier before issuing.')}</p>}
      </div>
      <aside>
        <section className="pcw-summary" aria-labelledby="po-package-title">
          <h2 id="po-package-title">{t('Sourcing Draft')}</h2>
          <dl>
            <div><dt>{t('Approved lines')}</dt><dd>{formatNumber(lines.length)}</dd></div>
            <div><dt>{t('Invited suppliers')}</dt><dd>{formatNumber(chosen.length)}</dd></div>
            <div><dt>{t('Currency')}</dt><dd>{currency || '—'}</dd></div>
            <div><dt>{t('Status')}</dt><dd>{saved ? t('Draft saved') : t('Not saved yet')}</dd></div>
          </dl>
          {lines.length > 0 && <ul className="aw-list">{lines.slice(0, 6).map(row => <li key={row.materialRequestItemId} className="aw-small"><bdi>{row.materialName ?? t('Approved demand')}</bdi> · <span className="aw-mono">{row.quantity || '—'} {row.unit}</span></li>)}</ul>}
          {chosen.length > 0 && <p className="aw-small">{chosen.slice(0, 4).map(row => row.companyName).join(' · ')}{chosen.length > 4 ? ' …' : ''}</p>}
          <p className="aw-small aw-muted">{t('Saving does not notify suppliers. Issuing claims the allocated quantities and opens the RFQ to invited suppliers.')}</p>
        </section>
      </aside>
    </div>
    {confirmIssue && saved && <Dialog title={t('Issue this RFQ?')} busy={write.pending} onCancel={() => setConfirmIssue(false)}
      actions={<><button type="button" className="aw-btn aw-btn--primary" disabled={write.pending} onClick={issue}>{write.pending ? t('Saving…') : t('Confirm issue')}</button>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setConfirmIssue(false)}>{t('Keep as draft')}</button></>}>
      <p>{t('Issuing claims the selected quantities and gives the selected suppliers access to the RFQ.')}</p>
      <p className="aw-small aw-muted">{t('The saved draft is issued. Save first if you changed anything since the last save.')}</p>
    </Dialog>}
    {confirmReload && <Dialog title={t('Reload latest RFQ')} busy={write.pending} onCancel={() => setConfirmReload(false)}
      actions={<><button type="button" className="aw-btn aw-btn--primary" disabled={write.pending} onClick={reload}>{t('Reload')}</button>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setConfirmReload(false)}>{t('Cancel')}</button></>}>
      <p>{t('Reloading replaces your unsaved RFQ changes with the saved draft.')}</p>
    </Dialog>}
  </div>
}
