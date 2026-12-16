import { useEffect, useRef, useState } from 'react'
import { getAuditLog } from './auditApi'
import type { AuditFilter, AuditPage } from './auditApi'
import './audit.css'

const emptyFilter: AuditFilter = { workflow: '', reference: '' }
const dateTime = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'medium' })

function displayValue(field: string, value: string | null) {
  if (value === null) return 'Not set'
  return field === 'Status'
    ? value.replace(/([a-z])([A-Z])/g, (_, first: string, second: string) => `${first} ${second.toLowerCase()}`)
    : value
}

export function AuditLog() {
  const heading = useRef<HTMLHeadingElement>(null)
  const [draft, setDraft] = useState<AuditFilter>(emptyFilter)
  const [filter, setFilter] = useState<AuditFilter>(emptyFilter)
  const [cursors, setCursors] = useState<number[]>([])
  const [revision, setRevision] = useState(0)
  const [result, setResult] = useState<{ key: string; page?: AuditPage; error?: string }>()
  const before = cursors.at(-1) ?? null
  const key = JSON.stringify([filter, before, revision])
  const page = result?.key === key ? result.page : undefined
  const error = result?.key === key ? result.error : undefined

  useEffect(() => { heading.current?.focus() }, [])
  useEffect(() => {
    const controller = new AbortController()
    getAuditLog(filter, before, controller.signal).then(
      (data) => { if (!controller.signal.aborted) setResult({ key, page: data }) },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setResult({ key, error: failure instanceof Error ? failure.message : 'Couldn’t load the audit log.' })
        }
      },
    )
    return () => controller.abort()
  }, [filter, before, key])

  function apply(next: AuditFilter) {
    setFilter({ ...next, reference: next.reference.trim() })
    setCursors([])
    setRevision((value) => value + 1)
  }

  return (
    <>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>Audit log</h1>
          <p>Find who changed a compliance task or grievance and when it happened.</p>
        </div>
        <button className="secondary-button" type="button" onClick={() => apply(filter)}>Refresh log</button>
      </header>
      <section className="directory-card" aria-label="Workflow audit events">
        <form className="directory-tools audit-filters" onSubmit={(event) => { event.preventDefault(); apply(draft) }}>
          <div className="directory-department-filter">
            <label htmlFor="audit-workflow">Workflow</label>
            <select id="audit-workflow" value={draft.workflow}
              onChange={(event) => setDraft({ ...draft, workflow: event.target.value as AuditFilter['workflow'] })}>
              <option value="">All workflows</option>
              <option value="compliance">Compliance</option>
              <option value="grievance">Grievance</option>
            </select>
          </div>
          <div className="directory-search">
            <label htmlFor="audit-reference">Exact reference</label>
            <input id="audit-reference" maxLength={50} value={draft.reference} placeholder="Case reference or record ID"
              onChange={(event) => setDraft({ ...draft, reference: event.target.value })} />
          </div>
          <button type="submit" className="secondary-button">Apply filters</button>
        </form>
        {error ? <p className="directory-state" role="alert">{error}</p>
          : !page ? <p className="directory-state" role="status">Loading audit events…</p>
            : page.events.length === 0 ? <p className="directory-state" role="status">No audit events match these filters.</p>
              : <div className="directory-table-wrap" role="region" aria-label="Audit event table" tabIndex={0}>
                <table className="directory-table audit-table">
                  <thead><tr><th scope="col">When (local)</th><th scope="col">Changed by</th><th scope="col">Action</th><th scope="col">Record</th><th scope="col">Changes</th></tr></thead>
                  <tbody>
                    {page.events.map((item) => (
                      <tr key={item.id}>
                        <td><time dateTime={item.occurredAt}>{dateTime.format(new Date(item.occurredAt))}</time></td>
                        <td>{item.actorName}<span className="audit-secondary">{item.actorId}</span></td>
                        <th scope="row">{item.action}<span className="audit-secondary audit-workflow">{item.workflow}</span></th>
                        <td>{item.targetType}<span className="audit-secondary">{item.reference}</span></td>
                        <td><dl className="audit-changes">
                          {item.changes.map(({ field, previousValue, newValue }) => (
                            <div key={field}>
                              <dt>{field}</dt>
                              <dd>{previousValue !== null && <>From {displayValue(field, previousValue)} to </>}{displayValue(field, newValue)}</dd>
                            </div>
                          ))}
                        </dl></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>}
        {(cursors.length > 0 || page?.nextBefore != null) && <div className="directory-actions audit-pagination" aria-label="Audit log pages">
          <button type="button" className="secondary-button" disabled={cursors.length === 0}
            onClick={() => setCursors(cursors.slice(0, -1))}>Newer events</button>
          <button type="button" className="secondary-button" disabled={page?.nextBefore == null}
            onClick={() => { if (page?.nextBefore != null) setCursors([...cursors, page.nextBefore]) }}>Older events</button>
        </div>}
      </section>
    </>
  )
}
