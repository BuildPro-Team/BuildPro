import { useCallback, useId, useState } from 'react'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { MaterialPhoto } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Day, Dialog, Failure, Instant, LinkButton, Loading, Masthead, Notice, Pill } from '../manager-workspace/ManagerKit.jsx'
import { DeadlineTag, DecimalField, Money, Quantity } from '../procurement-workspace/ProcurementKit.jsx'
import { lineAmount, lineMessages, previewTotal, quotationLines } from '../procurement-workspace/procurementModel.js'

/** SU-06 · Quotation Builder for one invitation, using the existing draft, edit and submit quotation APIs. */
export function QuotationBuilder({ apis, rfqId, onError }) {
  const read = useProjectRead(useCallback(async signal => {
    const workspace = await apis.quotations.workspace(rfqId, signal)
    const detail = workspace.quotationId ? await apis.quotations.supplierDetail(workspace.quotationId, rfqId, signal) : null
    return { workspace, detail }
  }, [apis.quotations, rfqId]), null, onError)
  usePageTrail([{ workspace: true }, { label: t('RFQ Invitations'), href: '/supplier/rfqs' }, { label: read.data?.workspace.title ?? t('RFQ details'), href: `/supplier/rfqs/${rfqId}` }, { label: t('Quotation Builder') }])
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('quotation')} /></div>
  if (read.status === 'error') return <div className="aw-page"><LinkButton href={`/supplier/rfqs/${rfqId}`} icon="arrowBack">{t('Back to RFQ')}</LinkButton><Failure error={read.error} onRetry={read.reload} /></div>
  return <Builder key={read.data.detail?.etag ?? 'new'} apis={apis} rfqId={rfqId} initial={read.data} onReload={read.reload} onDenied={read.fail} />
}

const emptyLine = item => ({ offeredQuantity: item.requestedQuantity, unitPrice: '', days: '' })

function Builder({ apis, rfqId, initial, onReload, onDenied }) {
  const { workspace } = initial
  const [detail, setDetail] = useState(initial.detail)
  const quote = detail?.quotation
  const editable = quote ? quote.canEdit : workspace.canCreate
  const [payment, setPayment] = useState(quote?.paymentTerms ?? '')
  const [chosen, setChosen] = useState(() => Object.fromEntries((quote?.items ?? []).map(item => [item.rfqItemId, {
    offeredQuantity: item.offeredQuantity, unitPrice: item.unitPrice, days: item.estimatedDeliveryDays?.toString() ?? '' }])))
  const [changed, setChanged] = useState(false); const [showErrors, setShowErrors] = useState(false); const [confirm, setConfirm] = useState(false); const [notice, setNotice] = useState('')
  const write = useProjectWrite(); const paymentId = useId()
  const draft = quotationLines(workspace.items, chosen)
  const lineCount = Object.keys(chosen).length

  const touch = () => { setChanged(true); setNotice(''); write.clear() }
  const toggle = item => { touch(); setChosen(previous => { const next = { ...previous }; if (next[item.rfqItemId]) delete next[item.rfqItemId]; else next[item.rfqItemId] = emptyLine(item); return next }) }
  const change = (id, key, value) => { touch(); setChosen(previous => ({ ...previous, [id]: { ...previous[id], [key]: value } })) }

  async function save() {
    setShowErrors(true)
    if (Object.keys(draft.issues).length) return
    const body = { currencyCode: workspace.currencyCode, paymentTerms: payment.trim() || null, items: draft.lines }
    const result = await write.run(signal => quote ? apis.quotations.replace(quote.quotationId, rfqId, body, detail.etag, signal) : apis.quotations.create(rfqId, body, signal))
    if (result.ok) { setDetail(result.value); setChanged(false); setNotice(t('Draft quotation saved. Submit it when your offer is final.')) }
    else if (result.error && [401, 403, 404].includes(result.error.status)) onDenied(result.error)
  }
  async function submit() {
    const result = await write.run(signal => apis.quotations.submit(quote.quotationId, rfqId, detail.etag, signal))
    setConfirm(false)
    if (result.ok) { setDetail(result.value); setNotice(t('Quotation submitted. Submitted terms are read-only.')) }
    else if (result.error && [401, 403, 404].includes(result.error.status)) onDenied(result.error)
  }

  const total = editable ? draft.total : quote ? previewTotal(quote.items.map(item => ({ quantity: item.offeredQuantity, unitPrice: item.unitPrice }))) : null
  return <div className="aw-page">
    <TopbarActions><LinkButton href={`/supplier/rfqs/${rfqId}`} icon="arrowBack">{t('Back to RFQ')}</LinkButton></TopbarActions>
    <Masthead titleId="su-quote-title" eyebrow={t('Commercial quotation')} title={<bdi>{workspace.title}</bdi>} wide
      lede={t('Offer some or all requested lines, within the requested quantities, in the RFQ currency. Only your own quotation is shown.')}
      badge={<span className="pcw-row__meta"><Pill tone="neutral" mono>{workspace.currencyCode}</Pill>
        <Pill tone={quote?.status === 'SUBMITTED' ? 'success' : quote ? 'info' : 'neutral'}>{quote?.status === 'SUBMITTED' ? t('Submitted') : quote ? t('Draft') : t('Not started')}</Pill></span>}>
      <DeadlineTag deadline={workspace.submissionDeadline} />
    </Masthead>
    {notice && <Notice tone="success">{notice}</Notice>}
    {write.error && <Notice tone="error" action={<button type="button" className="aw-btn aw-btn--secondary aw-btn--small" disabled={write.pending} onClick={onReload}>{t('Reload latest quotation')}</button>}>{t(write.error.message)}</Notice>}
    {!editable && !quote && <Notice tone="info">{t('The response deadline has passed.')}</Notice>}
    {quote?.status === 'SUBMITTED' && <Notice tone="info">{t('Submitted')} <Instant value={quote.submittedAt} /> · {t('Submitted terms are read-only.')}</Notice>}
    <div className="pcw-layout">
      <div className="sw-stack">
        <section className="aw-card aw-card--pad" aria-labelledby="su-lines-title">
          <header className="aw-card__header"><div><h2 id="su-lines-title">{t('Offered lines')}</h2>
            <p className="aw-small aw-muted">{editable ? t('Select the materials you can supply. Unit prices are in {currency}.', { currency: workspace.currencyCode }) : t('Lines in this quotation.')}</p></div></header>
          <ul className="pcw-rows">{workspace.items.map(item => {
            const line = chosen[item.rfqItemId]; const issue = showErrors || ['LIMIT', 'FORMAT', 'PRICE', 'DAYS'].includes(draft.issues[item.rfqItemId]) ? draft.issues[item.rfqItemId] : null
            const saved = quote?.items.find(entry => entry.rfqItemId === item.rfqItemId)
            if (!editable && !saved) return null
            return <li key={item.rfqItemId} className={`pcw-row${line || saved ? ' pcw-row--selected' : ''}`}>
              <span className="pcw-row__main"><span className="pcw-thumb"><MaterialPhoto name={item.materialName} sizes="56px" /></span>
                <span className="pcw-row__text"><strong><bdi>{item.materialName}</bdi></strong>
                  <span className="aw-small">{t('Requested')} <Quantity value={item.requestedQuantity} unit={item.unit} />{item.requiredDeliveryDate && <> · {t('Required')} <Day value={item.requiredDeliveryDate} /></>}</span>
                  {item.specification && <span className="aw-small aw-muted"><bdi>{item.specification}</bdi></span>}</span></span>
              {editable ? <>
                <button type="button" className={`aw-btn aw-btn--small ${line ? 'aw-btn--secondary' : 'aw-btn--primary'}`} aria-pressed={Boolean(line)} disabled={write.pending}
                  onClick={() => toggle(item)} aria-label={line ? t('Remove {name} from the quotation', { name: item.materialName }) : t('Quote {name}', { name: item.materialName })}>{line ? t('Remove') : t('Quote this line')}</button>
                {line && <div className="pcw-row__fields">
                  <DecimalField label={t('Offered quantity ({unit})', { unit: item.unit })} value={line.offeredQuantity} disabled={write.pending} onChange={value => change(item.rfqItemId, 'offeredQuantity', value)}
                    error={issue && issue !== 'PRICE' && issue !== 'DAYS' ? (issue === 'LIMIT' ? 'Offer no more than the requested quantity.' : lineMessages[issue]) : undefined} />
                  <DecimalField label={t('Unit price ({currency})', { currency: workspace.currencyCode })} value={line.unitPrice} maxLength={20} disabled={write.pending} onChange={value => change(item.rfqItemId, 'unitPrice', value)}
                    error={issue === 'PRICE' || (showErrors && issue === 'REQUIRED' && !line.unitPrice.trim()) ? lineMessages.PRICE : undefined} />
                  <DecimalField label={t('Delivery days (optional)')} value={line.days} maxLength={10} mode="numeric" disabled={write.pending} onChange={value => change(item.rfqItemId, 'days', value)}
                    error={issue === 'DAYS' ? lineMessages.DAYS : undefined} />
                  <span className="pcw-row__text"><span className="aw-label">{t('Line amount')}</span>
                    {lineAmount(line.offeredQuantity.trim(), line.unitPrice.trim()) ? <Money value={lineAmount(line.offeredQuantity.trim(), line.unitPrice.trim())} currency={workspace.currencyCode} /> : <span className="aw-muted">—</span>}</span>
                </div>}
              </> : <span className="pcw-row__text"><span><Quantity value={saved.offeredQuantity} unit={saved.unit} /> × <Money value={saved.unitPrice} currency={workspace.currencyCode} /></span>
                <span className="aw-small aw-muted">{saved.estimatedDeliveryDays == null ? t('Delivery estimate unavailable') : t('Estimated delivery in {days} days', { days: saved.estimatedDeliveryDays })}</span>
                <Money value={lineAmount(saved.offeredQuantity, saved.unitPrice)} currency={workspace.currencyCode} strong /></span>}
            </li>
          })}</ul>
        </section>
        <section className="aw-card aw-card--pad" aria-labelledby="su-terms-title">
          <h2 id="su-terms-title">{t('Payment terms')}</h2>
          {editable ? <div className="aw-field"><label htmlFor={paymentId}>{t('Payment terms (optional)')}</label>
            <textarea id={paymentId} rows={3} maxLength={2000} value={payment} disabled={write.pending} onChange={event => { touch(); setPayment(event.target.value) }} /></div>
            : <p className="aw-reading">{quote?.paymentTerms ? <bdi>{quote.paymentTerms}</bdi> : t('None specified')}</p>}
        </section>
        {editable && <div className="aw-actions">
          <button type="button" className="aw-btn aw-btn--primary" disabled={write.pending || (!quote && !lineCount && !payment.trim())} onClick={save}>{write.pending ? t('Saving…') : t('Save draft quotation')}</button>
          {quote?.canSubmit !== undefined && <button type="button" className="aw-btn aw-btn--accent" disabled={write.pending || changed || !quote.canSubmit || !quote.items.length}
            onClick={() => { write.clear(); setConfirm(true) }}><Symbol name="taskAlt" size={16} /><span>{t('Submit quotation')}</span></button>}
        </div>}
        {editable && quote && changed && <p className="aw-small aw-muted">{t('You have unsaved changes. Save the draft before submitting it.')}</p>}
        {editable && quote && !quote.items.length && !changed && <p className="aw-small aw-muted">{t('Offer at least one line before submitting.')}</p>}
      </div>
      <aside><section className="pcw-summary" aria-labelledby="su-quote-summary">
        <h2 id="su-quote-summary">{t('Quotation summary')}</h2>
        <dl>
          <div><dt>{t('Lines offered')}</dt><dd>{formatNumber(editable ? lineCount : quote?.items.length ?? 0)} / {formatNumber(workspace.items.length)}</dd></div>
          <div><dt>{t('Currency')}</dt><dd>{workspace.currencyCode}</dd></div>
          <div><dt>{t('Status')}</dt><dd>{quote?.status === 'SUBMITTED' ? t('Submitted') : quote ? (changed ? t('Unsaved changes') : t('Draft saved')) : t('Not saved yet')}</dd></div>
        </dl>
        <p className="aw-label pcw-on-dark">{t('Quoted total')}</p>
        <p className="pcw-summary__total">{total ? <Money value={total} currency={workspace.currencyCode} /> : '—'}</p>
        <p className="aw-small aw-muted">{t('Exact sum of offered quantity × unit price. Invalid entries are flagged, never rounded.')}</p>
      </section></aside>
    </div>
    {confirm && quote && <Dialog title={t('Submit this quotation?')} busy={write.pending} onCancel={() => setConfirm(false)}
      actions={<><button type="button" className="aw-btn aw-btn--primary" disabled={write.pending} onClick={submit}>{write.pending ? t('Submitting…') : t('Confirm submission')}</button>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setConfirm(false)}>{t('Keep as draft')}</button></>}>
      <p>{t('Submitting sends these terms to the buyer. Submitted terms are read-only.')}</p>
      <p className="aw-strong"><Money value={total} currency={workspace.currencyCode} /></p>
    </Dialog>}
  </div>
}
