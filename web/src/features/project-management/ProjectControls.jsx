import { useEffect, useId, useRef, useState } from 'react'
import { displayDate, projectNameError, roleLabel, searchError, trimProjectText } from './projectValidation.js'

export function ProjectNotice({ error, children }) {
  if (!error && !children) return null
  return <div className={error ? 'project-notice project-notice--error' : 'project-notice'} role={error ? 'alert' : 'status'}>{children ?? error.message}</div>
}
export function ProjectStatus({ status }) { return <span className={`project-status project-status--${status.toLowerCase()}`}>{status === 'ACTIVE' ? 'Active' : 'Completed'}</span> }
export function ProjectDate({ value }) { return <time dateTime={value}>{displayDate(value)}</time> }
export function BuyerRoles({ roles }) { return <ul className="project-roles" aria-label="Current buyer roles">{roles.map(role => <li key={role}>{roleLabel(role)}</li>)}</ul> }
export function ProjectLoading({ label = 'Projects' }) { return <p className="project-state" role="status">Loading {label.toLowerCase()}…</p> }
export function ProjectFailure({ error, onRetry }) {
  return <div className="project-state"><ProjectNotice error={error} /><button type="button" className="auth-secondary" onClick={onRetry}>Reload latest data</button></div>
}
export function ProjectPagination({ page, onPage, label }) {
  if (!page || page.totalPages < 2 && page.number === 1) return null
  return <nav className="project-pagination" aria-label={`${label} pagination`}>
    <button type="button" className="auth-secondary" disabled={page.number <= 1} onClick={() => onPage(page.number - 1)}>Previous</button>
    <span>Page {page.number} of {Math.max(page.totalPages, page.number)}</span>
    <button type="button" className="auth-secondary" disabled={page.number >= page.totalPages} onClick={() => onPage(page.number + 1)}>Next</button>
  </nav>
}
export function ProjectFilters({ label, query, onChange, projectList = false }) {
  const id = useId(); const [search, setSearch] = useState(query.search ?? ''); const [error, setError] = useState(null)
  function apply(event) {
    event.preventDefault(); const next = searchError(search); setError(next)
    if (!next) onChange({ ...query, search: trimProjectText(search), page: 1 })
  }
  return <form className="project-filters" onSubmit={apply} noValidate aria-label={`${label} filters`}>
    <div className="project-field project-search"><label htmlFor={id}>{`Search ${label.toLowerCase()}`}</label>
      <div className="project-search-input"><input id={id} type="search" value={search} onChange={event => { setSearch(event.target.value); setError(null) }} aria-invalid={Boolean(error)} aria-describedby={error ? `${id}-error` : undefined} /><button className="auth-secondary" type="submit">Search</button></div>
      {error && <p className="project-field-error" id={`${id}-error`} role="alert">{error}</p>}
    </div>
    {projectList && <div className="project-field"><label htmlFor={`${id}-status`}>Status</label><select id={`${id}-status`} value={query.status ?? ''} onChange={event => onChange({ ...query, status: event.target.value, page: 1 })}><option value="">All statuses</option><option value="ACTIVE">Active</option><option value="COMPLETED">Completed</option></select></div>}
    <div className="project-field"><label htmlFor={`${id}-sort`}>Name order</label><select id={`${id}-sort`} value={query.direction ?? 'asc'} onChange={event => onChange({ ...query, direction: event.target.value, page: 1 })}><option value="asc">A to Z</option><option value="desc">Z to A</option></select></div>
    <div className="project-field"><label htmlFor={`${id}-size`}>Per page</label><select id={`${id}-size`} value={query.pageSize ?? 25} onChange={event => onChange({ ...query, pageSize: Number(event.target.value), page: 1 })}>{[10, 25, 50].map(size => <option value={size} key={size}>{size}</option>)}</select></div>
  </form>
}
export function ProjectNameForm({ label = 'Project name', value, onChange, onSubmit, onCancel, pending, error, submitLabel, disabled = false }) {
  const id = useId(); const input = useRef(null); const [localError, setLocalError] = useState(null)
  const validation = localError || (error?.fields?.includes('name') || error?.status === 422 ? 'Enter a valid Project name of 1–200 characters.' : null)
  useEffect(() => { input.current?.focus() }, [])
  useEffect(() => { if (error?.status === 422) input.current?.focus() }, [error])
  function submit(event) {
    event.preventDefault(); if (pending || disabled) return
    const next = projectNameError(value); setLocalError(next)
    if (next) { input.current?.focus(); return }
    onSubmit(trimProjectText(value))
  }
  return <form onSubmit={submit} noValidate aria-busy={pending} className="project-name-form">
    <div className="project-field"><label htmlFor={id}>{label}</label><input ref={input} id={id} required value={value} disabled={pending} onChange={event => { onChange(event.target.value); if (localError) setLocalError(projectNameError(event.target.value)) }} aria-invalid={Boolean(validation)} aria-describedby={`${id}-hint${validation ? ` ${id}-error` : ''}`} />
      <p className="project-hint" id={`${id}-hint`}>1–200 characters. {Array.from(trimProjectText(value)).length} used.</p>
      {validation && <p className="project-field-error" id={`${id}-error`}>{validation}</p>}
    </div>
    <ProjectNotice error={error} />
    <div className="project-actions"><button className="auth-primary" type="submit" disabled={pending || disabled}>{pending ? 'Saving…' : submitLabel}</button><button className="auth-secondary" type="button" disabled={pending} onClick={onCancel}>Cancel</button></div>
  </form>
}

export function ProjectConfirm({ title, children, confirmLabel, pending, onConfirm, onCancel }) {
  const dialog = useRef(null); const cancel = useRef(null); const id = useId()
  useEffect(() => {
    const prior = document.activeElement; const element = dialog.current
    element.showModal(); cancel.current?.focus()
    return () => { element.close(); if (prior?.isConnected) prior.focus() }
  }, [])
  return <dialog ref={dialog} className="project-confirm" aria-labelledby={`${id}-title`} aria-describedby={`${id}-description`} onKeyDown={event => {
    if (event.key !== 'Tab') return
    const buttons = [...dialog.current.querySelectorAll('button:not(:disabled)')]
    if (!buttons.length) { event.preventDefault(); return }
    const first = buttons[0]; const last = buttons.at(-1)
    if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus() }
    else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus() }
  }} onCancel={event => { event.preventDefault(); if (!pending) onCancel() }}>
    <h2 id={`${id}-title`}>{title}</h2><div id={`${id}-description`}>{children}</div>
    <div className="project-actions"><button ref={cancel} className="auth-secondary" disabled={pending} onClick={onCancel}>Cancel</button><button className="auth-primary" disabled={pending} onClick={onConfirm}>{pending ? 'Saving…' : confirmLabel}</button></div>
  </dialog>
}
