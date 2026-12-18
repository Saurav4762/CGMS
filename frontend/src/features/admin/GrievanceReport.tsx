import { useEffect, useRef, useState } from 'react'
import { AuditLog } from './AuditLog'
import { getReportedGrievances, grievanceLabels } from './reportingApi'
import type { CasePage } from './reportingApi'

const date = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' })

export function GrievanceReport({ status, department, onClose }: {
  status: string; department: string; onClose: () => void
}) {
  const heading = useRef<HTMLHeadingElement>(null)
  const [page, setPage] = useState(1)
  const [result, setResult] = useState<CasePage>()
  const [error, setError] = useState('')
  const [selected, setSelected] = useState<CasePage['rows'][number]>()

  useEffect(() => {
    const controller = new AbortController()
    getReportedGrievances(status, department, page, controller.signal).then(
      (data) => { if (!controller.signal.aborted) setResult(data) },
      (failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Could not load grievances.')
      },
    )
    return () => controller.abort()
  }, [status, department, page])

  useEffect(() => {
    if (!selected) heading.current?.focus()
  }, [selected, page])

  function changePage(next: number) {
    setResult(undefined)
    setPage(next)
  }

  if (selected) return (
    <div className="report-history">
      <button className="secondary-button" type="button" onClick={() => setSelected(undefined)}>Back to cases</button>
      <p>{selected.subject} · {selected.department} · {grievanceLabels[selected.status]}</p>
      <AuditLog caseReference={selected.reference} />
    </div>
  )

  return (
    <section className="directory-card report-cases" aria-labelledby="case-list-heading">
      <div className="directory-tools">
        <h2 id="case-list-heading" ref={heading} tabIndex={-1}>{grievanceLabels[status]} grievances</h2>
        <button type="button" className="secondary-button" onClick={onClose}>Close list</button>
      </div>
      {error ? <p role="alert" className="notice">{error}</p>
        : !result ? <p className="directory-state" role="status">Loading cases…</p>
        : result.total === 0 ? <p className="directory-state">No cases match this selection.</p> : (
          <>
            <ul className="report-deadline-list" role="list">
              {result.rows.map((item) => (
                <li className="report-case" key={item.reference}>
                  <div className="report-deadline-title">
                    <h3>{item.subject}</h3>
                    <p>{item.reference} · {item.department} · {item.category ?? 'Uncategorized'}</p>
                    <p>Submitted {date.format(new Date(item.submittedAt))}
                      {item.closedAt && <> · Closed {date.format(new Date(item.closedAt))}</>}</p>
                  </div>
                  <span className="user-status">{grievanceLabels[item.status]}</span>
                  <button type="button" className="secondary-button" onClick={() => setSelected(item)}>
                    View history<span className="sr-only"> for {item.reference}</span>
                  </button>
                </li>
              ))}
            </ul>
            <div className="report-pagination">
              <span>{result.total} {result.total === 1 ? 'case' : 'cases'} · Page {result.page} of {result.lastPage}</span>
              {result.lastPage > 1 && <div className="directory-actions">
                <button type="button" className="secondary-button" disabled={result.page === 1}
                  onClick={() => changePage(result.page - 1)}>Previous</button>
                <button type="button" className="secondary-button" disabled={result.page === result.lastPage}
                  onClick={() => changePage(result.page + 1)}>Next</button>
              </div>}
            </div>
          </>
        )}
    </section>
  )
}
