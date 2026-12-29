import { useEffect, useState } from 'react'
import { readJsonResponse } from '../../shared/api'
import { tabFetch } from '../../shared/tabSession'
import { AuditEventEntry } from '../admin/AuditLog'
import type { AuditPage } from '../admin/auditApi'

export function CaseAuditHistory({ endpoint, reference }: { endpoint: string; reference: string }) {
  const [load, setLoad] = useState<{ before: number | null }>()
  const [history, setHistory] = useState<AuditPage>()
  const [error, setError] = useState('')

  useEffect(() => {
    if (!load) return
    const controller = new AbortController()
    const query = load.before === null ? '' : '?before=' + load.before
    tabFetch(`${endpoint}/${encodeURIComponent(reference)}/history${query}`, { signal: controller.signal, cache: 'no-store' })
      .then((response) => readJsonResponse<AuditPage>(response, 'You don’t have access to this case history.'))
      .then((page) => {
        if (controller.signal.aborted) return
        setHistory((previous) => ({ ...page, events: [...previous?.events ?? [], ...page.events] }))
        setLoad(undefined)
      }, (failure: unknown) => {
        if (controller.signal.aborted) return
        setError(failure instanceof Error ? failure.message : 'Couldn’t load case history.')
        setLoad(undefined)
      })
    return () => controller.abort()
  }, [endpoint, reference, load])

  function request(before: number | null) {
    setError('')
    setLoad({ before })
  }

  return (
    <section className="grievance-detail-section" aria-label="Case audit history">
      <h3>Audit history</h3>
      {error && <p className="notice" role="alert">{error}</p>}
      {load && <p role="status">Loading audit events…</p>}
      {history ? <>
        {history.events.length ? <ol className="audit-events">
          {history.events.map((event) => <li key={event.id}><AuditEventEntry item={event} /></li>)}
        </ol> : <p className="field-hint">No audit events have been recorded for this case.</p>}
        {history.nextBefore !== null && <button type="button" className="secondary-button" disabled={Boolean(load)}
          onClick={() => request(history.nextBefore)}>Load older events</button>}
      </> : !load && <button type="button" className="secondary-button" onClick={() => request(null)}>View audit history</button>}
    </section>
  )
}
