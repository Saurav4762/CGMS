import { useEffect, useRef, useState } from 'react'
import { getAuditLog } from './auditApi'
import type { AuditFilter, AuditPage } from './auditApi'
import { taskStatusLabels } from '../compliance/taskPresentation'
import { grievanceLabels } from './reportingApi'
import './audit.css'

const statuses = {
  grievance: Object.entries(grievanceLabels).filter(([value]) => value !== 'Open'),
  compliance: Object.entries({ ObligationCreated: 'Obligation created', ...taskStatusLabels }),
  administration: [],
}

const emptyFilter: AuditFilter = { workflow: '', reference: '', status: '' }
const dateTime = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'medium' })

function displayValue(field: string, value: string | null) {
  if (value === null) return 'Not set'
  return field === 'Status'
    ? value.replace(/([a-z])([A-Z])/g, (_, first: string, second: string) => `${first} ${second.toLowerCase()}`)
    : value
}

type AuditItem = AuditPage['events'][number]

export function AuditEventEntry({ item, onHistory }: { item: AuditItem; onHistory?: () => void }) {
  const titleId = `audit-event-${item.id}`

  return (
    <article className="audit-event" aria-labelledby={titleId}>
      <div>
        <header className="audit-event-heading">
          <h2 id={titleId}>{onHistory && item.stage ? displayValue('Status', item.stage) : item.action}</h2>
          <span className="user-status audit-workflow">{item.workflow}</span>
        </header>
        <dl className="audit-event-meta">
          <div>
            <dt>Changed by</dt>
            <dd><strong>{item.actorName}</strong>
              {item.actorId && <details className="audit-actor-id">
                <summary>Actor ID</summary>
                <code>{item.actorId}</code>
              </details>}
            </dd>
          </div>
          <div>
            <dt>When (local)</dt>
            <dd><time dateTime={item.occurredAt}>{dateTime.format(new Date(item.occurredAt))}</time></dd>
          </div>
          <div className="audit-event-reference">
            <dt>{item.targetType} reference</dt>
            <dd><code>{item.reference}</code></dd>
          </div>
        </dl>
      </div>
      {onHistory ? <div className="audit-changes">
        {item.stage && <p>{item.action}</p>}
        <button className="secondary-button" type="button" onClick={onHistory}>
          View history<span className="sr-only"> for {item.reference}</span>
        </button>
      </div> : item.changes.length === 0 ? item.actorId && <p className="audit-changes">No field changes recorded.</p> : (
        <dl className="audit-changes" aria-label="Recorded changes">
          {item.changes.map(({ field, previousValue, newValue }) => (
            <div key={field}>
              <dt>{field}</dt>
              <dd>
                {previousValue !== null && <>
                  <span className="sr-only">From </span><span className="audit-previous">{displayValue(field, previousValue)}</span>
                  <span className="audit-change-arrow" aria-hidden="true"> → </span><span className="sr-only"> to </span>
                </>}
                <strong>{displayValue(field, newValue)}</strong>
              </dd>
            </div>
          ))}
        </dl>
      )}
    </article>
  )
}

export function AuditLog({ caseReference, historyWorkflow = 'grievance' }: { caseReference?: string; historyWorkflow?: AuditFilter['workflow'] }) {
  const initial: AuditFilter = caseReference ? { ...emptyFilter, workflow: historyWorkflow, reference: caseReference } : emptyFilter
  const heading = useRef<HTMLHeadingElement>(null)
  const [selected, setSelected] = useState<AuditItem>()
  const [typing, setTyping] = useState(false)
  const [filter, setFilter] = useState<AuditFilter>(initial)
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
    function loadEvents() {
      getAuditLog({ ...filter, reference: filter.reference.trim() }, before, controller.signal, !caseReference).then(
        (data) => { if (!controller.signal.aborted) setResult({ key, page: data }) },
        (failure: unknown) => {
          if (!controller.signal.aborted) {
            setResult({ key, error: failure instanceof Error ? failure.message : 'Couldn’t load the audit log.' })
          }
        },
      )
    }
    const timer = window.setTimeout(loadEvents, typing ? 300 : 0)
    return () => {
      window.clearTimeout(timer)
      controller.abort()
    }
  }, [filter, before, key, typing, caseReference])

  function apply(next: AuditFilter, editingReference = false) {
    setTyping(editingReference)
    setFilter(next)
    setCursors([])
    setRevision((value) => value + 1)
  }

  if (selected) return (
    <>
      <button type="button" className="secondary-button" onClick={() => setSelected(undefined)}>Back to results</button>
      <AuditLog key={selected.reference} caseReference={selected.reference} historyWorkflow={selected.workflow} />
    </>
  )

  return (
    <>
      <header className="directory-heading">
        <h1 ref={heading} tabIndex={-1}>{caseReference ? 'Audit history · ' + caseReference : 'Audit log'}</h1>
        <button className="secondary-button" type="button" onClick={() => apply(filter)}>Refresh log</button>
      </header>
      <section className="directory-card" aria-label="Workflow audit events">
        {!caseReference && <form className="directory-tools audit-filters" aria-label="Audit filters" onSubmit={(event) => { event.preventDefault(); apply(filter) }}>
          <div className="directory-department-filter">
            <label htmlFor="audit-workflow">Workflow</label>
            <select id="audit-workflow" value={filter.workflow}
              onChange={(event) => apply({ ...filter, status: '', workflow: event.target.value as AuditFilter['workflow'] })}>
              <option value="">All workflows</option>
              <option value="compliance">Compliance</option>
              <option value="grievance">Grievance</option>
              <option value="administration">Administration</option>
            </select>
          </div>
          <div className="directory-department-filter">
            <label htmlFor="audit-status">Status</label>
            <select id="audit-status" value={filter.status} disabled={!filter.workflow || filter.workflow === 'administration'}
              onChange={(event) => apply({ ...filter, status: event.target.value })}>
              <option value="">{filter.workflow ? 'All statuses' : 'Select workflow first'}</option>
              {filter.workflow && statuses[filter.workflow].map(([value, label]) => (
                <option key={value} value={value}>{label}</option>
              ))}
            </select>
          </div>
          <div className="directory-search">
            <label htmlFor="audit-reference">Exact reference</label>
            <input id="audit-reference" maxLength={50} value={filter.reference} placeholder="Case reference or record ID"
              onChange={(event) => apply({ ...filter, reference: event.target.value }, Boolean(event.target.value))} />
          </div>
          <div className="directory-actions">
            <button type="submit" className="primary-button">Apply filters</button>
            <button type="button" className="secondary-button" onClick={() => apply(emptyFilter)}>Clear filters</button>
          </div>
        </form>}
        <div role="status" className="audit-result-status">
          {!error && (!page ? 'Loading audit events…' : page.events.length === 0 ? 'No audit events match these filters.'
            : !caseReference ? `Current stage · ${page.events.length} ${page.events.length === 1 ? 'record' : 'records'} on this page`
            : `${page.events.length} ${page.events.length === 1 ? 'event' : 'events'} on this page`)}
        </div>
        {error ? <p className="directory-state" role="alert">{error}</p>
          : page && page.events.length > 0 && (
            <ol className="audit-events" role="list">
              {page.events.map((item) => <li key={item.id}><AuditEventEntry item={item} onHistory={caseReference ? undefined : () => setSelected(item)} /></li>)}
            </ol>
          )}
        {(cursors.length > 0 || page?.nextBefore != null) && <nav className="directory-actions audit-pagination" aria-label="Audit log pages">
          <button type="button" className="secondary-button" disabled={cursors.length === 0}
            onClick={() => setCursors(cursors.slice(0, -1))}>Newer events</button>
          <button type="button" className="secondary-button" disabled={page?.nextBefore == null}
            onClick={() => { if (page?.nextBefore != null) setCursors([...cursors, page.nextBefore]) }}>Older events</button>
        </nav>}
      </section>
    </>
  )
}
