import { useCallback, useId, useState } from 'react'
import { useProjectRead, useProjectWrite } from '../project-management/useProjectRequests.js'
import { refreshAfterWrite } from '../supplier-catalog/supplierApi.js'
import { availabilityLabel } from '../supplier-catalog/supplierValidation.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { IllustrativeLabel, MaterialPhoto, ProcurementImage, SupplierCoverImage } from '../../components/ProcurementImage.jsx'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Dialog, Empty, Failure, LinkButton, Loading, Notice, Pill } from '../manager-workspace/ManagerKit.jsx'
import { CardMedia } from '../procurement-workspace/ProcurementKit.jsx'
import { availabilityTones } from '../procurement-workspace/procurementModel.js'
import { ownProfileOrAbsent, supplierFailure, supplierListingsPath, withMaterialNames } from './supplierModel.js'

/** SU-02 · Supplier Profile Management: absent, active and inactive profiles with the existing lifecycle operations. */
export function SupplierProfileStudio({ apis, onSessionExpired }) {
  usePageTrail([{ workspace: true }, { label: t('Supplier Profile') }])
  const read = useProjectRead(useCallback(signal => ownProfileOrAbsent(apis.suppliers, signal), [apis.suppliers]))
  if (read.status === 'loading') return <div className="aw-page"><Loading label={t('supplier profile')} /></div>
  if (read.status === 'error') return <div className="aw-page"><Failure error={supplierFailure(read.error)} onRetry={read.reload} /></div>
  return read.data ? <Profile apis={apis} initial={read.data} onSessionExpired={onSessionExpired} /> : <Initialize apis={apis} onCreated={read.replace} />
}

function Initialize({ apis, onCreated }) {
  const [name, setName] = useState(''); const write = useProjectWrite(); const id = useId()
  async function submit(event) {
    event.preventDefault()
    const result = await write.run(signal => apis.suppliers.createProfile(name, signal))
    if (result.ok) onCreated(result.value)
  }
  return <div className="aw-page">
    <section className="pcw-hero" aria-labelledby="su-init-title">
      <div className="pcw-hero__text">
        <p className="aw-eyebrow"><span className="aw-eyebrow__bar" aria-hidden="true" /><span>{t('Supplier onboarding')}</span></p>
        <h1 id="su-init-title" tabIndex={-1}>{t('Initialize Your Supplier Profile')}</h1>
        <p className="aw-lede">{t('Create your organization’s supplier profile to appear in the buyer directory and list catalog materials. Only the display name is stored.')}</p>
        <form className="aw-form" onSubmit={submit} aria-busy={write.pending}>
          <div className="aw-field"><label htmlFor={id}>{t('Supplier display name')}</label>
            <input id={id} value={name} maxLength={200} required disabled={write.pending} onChange={event => { write.clear(); setName(event.target.value) }} /></div>
          {write.error && <Notice tone="error">{t(supplierFailure(write.error).message)}</Notice>}
          <div className="aw-actions"><button type="submit" className="aw-btn aw-btn--primary" disabled={write.pending || !name.trim()}>{write.pending ? t('Saving…') : t('Create profile')}</button></div>
        </form>
      </div>
      <figure className="pcw-hero__media"><ProcurementImage name="showroom" priority sizes="(max-width: 1100px) 100vw, 42vw" /><figcaption className="pcw-hero__caption"><IllustrativeLabel /></figcaption></figure>
    </section>
  </div>
}

function Profile({ apis, initial, onSessionExpired }) {
  const [profile, setProfile] = useState(initial); const [dialog, setDialog] = useState(null); const [name, setName] = useState(''); const [notice, setNotice] = useState('')
  const write = useProjectWrite(); const nameId = useId()
  const company = profile.resource; const active = company.status === 'ACTIVE'
  const listings = useProjectRead(useCallback(async signal => {
    const page = await apis.suppliers.ownListings({ page: 1, pageSize: 4 }, signal)
    return { ...page, data: await withMaterialNames(apis.catalog, page.data, signal, onSessionExpired) }
  }, [apis.suppliers, apis.catalog, onSessionExpired]))

  async function run(operation, done) {
    const result = await write.run(operation)
    if (result.ok) { setProfile(result.value); setDialog(null); setNotice(done); return }
    if (result.error && refreshAfterWrite(result.error)) {
      const latest = await write.run(signal => ownProfileOrAbsent(apis.suppliers, signal))
      if (latest.ok && latest.value) { setProfile(latest.value); setNotice(t('The latest profile is loaded. Review it before trying again.')) }
    }
  }

  return <div className="aw-page">
    <TopbarActions><LinkButton href={supplierListingsPath} variant="primary" icon="inventory2">{t('Material Listings')}</LinkButton></TopbarActions>
    <section className="pcw-cover" aria-labelledby="su-profile-title">
      <SupplierCoverImage supplierId={company.supplierId} priority sizes="100vw" />
      <div className="pcw-cover__body">
        <div className="pcw-cover__text"><IllustrativeLabel>{t('Illustrative cover — not your facility')}</IllustrativeLabel>
          <h1 id="su-profile-title" tabIndex={-1}><bdi>{company.companyName}</bdi></h1>
          <span className="pcw-row__meta"><Pill tone={active ? 'success' : 'warning'}>{active ? t('Active') : t('Inactive')}</Pill>
            <span className="pcw-on-dark aw-small">{active ? t('Visible in the buyer directory') : t('Hidden from buyers')}</span></span></div>
        <div className="aw-actions">
          <button type="button" className="aw-btn aw-btn--secondary" onClick={() => { write.clear(); setName(company.companyName); setDialog('rename') }}><Symbol name="edit" size={16} /><span>{t('Edit display name')}</span></button>
          <button type="button" className={`aw-btn ${active ? 'aw-btn--danger-outline' : 'aw-btn--accent'}`} onClick={() => { write.clear(); setDialog(active ? 'deactivate' : 'activate') }}>{active ? t('Deactivate profile') : t('Activate profile')}</button>
        </div>
      </div>
    </section>
    {notice && <Notice tone="success">{notice}</Notice>}
    {write.error && !dialog && <Notice tone="error">{t(supplierFailure(write.error).message)}</Notice>}
    <div className="aw-split aw-split--7-5">
      <section className="aw-card aw-card--pad" aria-labelledby="su-gov-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Lifecycle')}</p><h2 id="su-gov-title">{t('Catalog Visibility & Lifecycle Governance')}</h2></div></header>
        <ol className="aw-timeline">
          <li className="aw-timeline__step aw-timeline__step--done"><span className="aw-timeline__dot" aria-hidden="true"><Symbol name="checkCircle" size={16} /></span><strong>{t('Profile created')}</strong><span className="aw-small aw-muted">{t('Display name stored for your organization.')}</span></li>
          <li className={`aw-timeline__step${active ? ' aw-timeline__step--current' : ''}`}><span className="aw-timeline__dot" aria-hidden="true">{active && <Symbol name="checkCircle" size={16} />}</span><strong>{t('Active')}</strong><span className="aw-small aw-muted">{t('Buyers can discover you and your listings; you can add and edit listings.')}</span></li>
          <li className={`aw-timeline__step${active ? '' : ' aw-timeline__step--current'}`}><span className="aw-timeline__dot" aria-hidden="true">{!active && <Symbol name="checkCircle" size={16} />}</span><strong>{t('Inactive')}</strong><span className="aw-small aw-muted">{t('Your listings are retained and hidden from buyers. Activate your profile to add or edit listings.')}</span></li>
        </ol>
        <p className="aw-small aw-muted">{t('Contact details, addresses and certifications are not stored by BuildPro and cannot be edited here.')}</p>
      </section>
      <section className="aw-card aw-card--pad" aria-labelledby="su-listed-title">
        <header className="aw-card__header"><div><p className="aw-label">{t('Catalog presence')}</p><h2 id="su-listed-title">{t('Listed Materials')}</h2></div>
          {listings.data && <span className="aw-small aw-muted">{t('{count} listings', { count: formatNumber(listings.data.page.totalItems) })}</span>}</header>
        {listings.status === 'loading' && <Loading label={t('listings')} />}
        {listings.status === 'error' && <Failure error={supplierFailure(listings.error)} onRetry={listings.reload} />}
        {listings.data && (listings.data.data.length ? <ul className="aw-gallery aw-gallery--2">{listings.data.data.map(row => <li key={row.supplierMaterialId}>
          <article className="aw-card pcw-card"><CardMedia><MaterialPhoto kind="supplier-products" id={row.supplierMaterialId} category={row.categoryName} name={row.name} sizes="(max-width: 760px) 100vw, 20vw" /></CardMedia>
            <div className="pcw-card__body"><h3>{row.name ? <bdi>{row.name}</bdi> : t('Material name unavailable')}</h3>
              <Pill tone={availabilityTones[row.availabilityStatus ?? 'UNSPECIFIED']}>{t(availabilityLabel(row.availabilityStatus))}</Pill></div></article></li>)}</ul>
          : <Empty title={t('No listings yet.')} icon="inventory2" />)}
        <LinkButton href={supplierListingsPath} icon="arrowForward">{t('Manage listings')}</LinkButton>
      </section>
    </div>
    {dialog === 'rename' && <Dialog title={t('Edit Supplier Display Name')} busy={write.pending} onCancel={() => setDialog(null)}
      actions={<><button type="button" className="aw-btn aw-btn--primary" disabled={write.pending || !name.trim() || name.trim() === company.companyName}
        onClick={() => run(signal => apis.suppliers.renameProfile(name, profile.revision, signal), t('Display name saved.'))}>{write.pending ? t('Saving…') : t('Save display name')}</button>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setDialog(null)}>{t('Cancel')}</button></>}>
      <div className="aw-field"><label htmlFor={nameId}>{t('Supplier display name')}</label><input id={nameId} value={name} maxLength={200} disabled={write.pending} onChange={event => { write.clear(); setName(event.target.value) }} /></div>
      {write.error && <Notice tone="error">{t(supplierFailure(write.error).message)}</Notice>}
    </Dialog>}
    {(dialog === 'deactivate' || dialog === 'activate') && <Dialog tone={dialog === 'deactivate' ? 'danger' : 'neutral'} busy={write.pending}
      title={dialog === 'deactivate' ? t('Deactivate Supplier Profile?') : t('Activate Supplier Profile?')} onCancel={() => setDialog(null)}
      actions={<><button type="button" className={`aw-btn ${dialog === 'deactivate' ? 'aw-btn--danger' : 'aw-btn--primary'}`} disabled={write.pending}
        onClick={() => run(signal => apis.suppliers.setActive(dialog === 'activate', profile.revision, signal), dialog === 'activate' ? t('Profile activated.') : t('Profile deactivated.'))}>
        {write.pending ? t('Saving…') : dialog === 'deactivate' ? t('Deactivate profile') : t('Activate profile')}</button>
        <button type="button" className="aw-btn aw-btn--secondary" disabled={write.pending} onClick={() => setDialog(null)}>{t('Cancel')}</button></>}>
      <p>{dialog === 'deactivate' ? t('Your listings are retained and hidden from buyers. Activate your profile to add or edit listings.') : t('Buyers can discover you and your listings; you can add and edit listings.')}</p>
      {write.error && <Notice tone="error">{t(supplierFailure(write.error).message)}</Notice>}
    </Dialog>}
  </div>
}
