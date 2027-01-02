import { useContext, useEffect, useRef, useState } from 'react'
import { t } from '../i18n/i18n.js'
import { RecordImageContext } from './RecordImageContext.js'
import './recordImage.css'

const maxBytes = 5 * 1024 * 1024
const guid = /^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$/i
const types = ['image/jpeg', 'image/png']
const changed = new EventTarget()

export function RecordImage({ kind, id, supplierId, ...props }) {
  if (!guid.test(id ?? '') || supplierId != null && !guid.test(supplierId)) return <>{props.fallback}{props.badge}</>
  const path = supplierId == null ? `/images/${kind}/${id.toLowerCase()}`
    : `/images/supplier-products/${supplierId.toLowerCase()}/materials/${id.toLowerCase()}`
  return <ImageResource key={path} path={path} {...props} />
}

function ImageResource({ path, fallback, className = '', alt = '', edit = false, hidePicture = false, badge, onChanged }) {
  const request = useContext(RecordImageContext)
  const input = useRef(null)
  const [status, setStatus] = useState(null)
  const [failed, setFailed] = useState(null)
  const [selection, setSelection] = useState(null)
  const [notice, setNotice] = useState('')
  const [busy, setBusy] = useState(false)
  const controller = useRef(null)

  useEffect(() => {
    if (!request) return undefined
    const lifetime = new AbortController()
    controller.current = lifetime
    let revision = 0
    const load = async () => {
      const current = ++revision
      try {
        const { data } = await request(`${path}/status`, { signal: lifetime.signal })
        if (!lifetime.signal.aborted && current === revision) setStatus(data)
      } catch {
        if (!lifetime.signal.aborted && current === revision) setStatus(null)
      }
    }
    load()
    changed.addEventListener(path, load)
    return () => { lifetime.abort(); changed.removeEventListener(path, load) }
  }, [path, request])

  useEffect(() => selection ? () => URL.revokeObjectURL(selection.url) : undefined, [selection])

  function select(event) {
    const file = event.target.files?.[0]
    event.target.value = ''
    if (!file) return
    const valid = types.includes(file.type) && file.size > 0 && file.size <= maxBytes
    setSelection(valid ? { file, url: URL.createObjectURL(file) } : null)
    setNotice(valid ? '' : 'Choose a JPEG or PNG image up to 5 MB.')
  }

  async function change(method) {
    if (busy || !status?.canWrite) return
    const signal = controller.current.signal
    setBusy(true)
    setNotice('')
    try {
      const { data } = await request(path, { method, body: method === 'PUT' ? selection.file : undefined, ifMatch: status.revision, signal })
      if (signal.aborted) return
      setStatus(data)
      setFailed(null)
      setSelection(null)
      changed.dispatchEvent(new Event(path))
    } catch (error) {
      if (signal.aborted) return
      if ([403, 404, 412, 428].includes(error.status)) changed.dispatchEvent(new Event(path))
      setNotice(error.status === 412 ? 'The image changed. Review it before trying again.'
        : [400, 413, 415, 422].includes(error.status) ? 'Choose a JPEG or PNG image up to 5 MB and 4096 × 4096 pixels.'
        : 'The image could not be saved. Try again.')
      return
    } finally {
      if (!signal.aborted) setBusy(false)
    }
    if (!signal.aborted) onChanged?.()
  }

  const saved = status?.hasImage && failed !== status.revision
  const picture = saved
    ? <img key={status.revision} className={`bp-uploaded-image ${className}`} src={`/api/v1${path}?revision=${encodeURIComponent(status.revision)}`}
        alt={alt} loading="lazy" decoding="async" onError={() => setFailed(status.revision)} />
    : <>{fallback}{badge}</>
  return <>
    {!hidePicture && picture}
    {edit && status?.canWrite && <div className="bp-image-controls" aria-busy={busy}>
      {selection && <img className="bp-image-preview" src={selection.url} alt={t('Image preview')} />}
      <div className="bp-image-actions">
        <input ref={input} type="file" accept="image/jpeg,image/png" onChange={select} hidden />
        <button className="auth-secondary" type="button" disabled={busy} onClick={() => input.current.click()}>{t(status.hasImage ? 'Choose replacement' : 'Choose image')}</button>
        {selection && <button className="auth-secondary" type="button" disabled={busy} onClick={() => change('PUT')}>{t('Save image')}</button>}
        {selection && <button className="auth-secondary" type="button" disabled={busy} onClick={() => setSelection(null)}>{t('Cancel preview')}</button>}
        {status.hasImage && <button className="auth-secondary" type="button" disabled={busy} onClick={() => change('DELETE')}>{t('Remove image')}</button>}
      </div>
      {notice && <p role="status">{t(notice)}</p>}
    </div>}
  </>
}
