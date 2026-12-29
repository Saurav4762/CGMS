import { useEffect, useRef, useState } from 'react'
import { formatDueDate, taskStatusLabels } from '../compliance/taskPresentation'
import { getAdminReport, grievanceLabels } from './reportingApi'
import type { AdminReport, DeadlineFilter, StatusCount } from './reportingApi'
import './reporting.css'
import { GrievanceReport } from './GrievanceReport'

function localDate() {
  const today = new Date()
  return [today.getFullYear(), String(today.getMonth() + 1).padStart(2, '0'), String(today.getDate()).padStart(2, '0')].join('-')
}

function CaseCount({ status, count, onSelect }: { status: string; count: number; onSelect: (status: string) => void }) {
  return (
    <button type="button" className="report-case-count" onClick={() => onSelect(status)}
      aria-label={'View ' + count + ' ' + grievanceLabels[status].toLowerCase() + ' grievances'}>
      {count}
    </button>
  )
}

function StatusBreakdown({ title, rows, labels, onSelect }: {
  title: string; rows: StatusCount[]; labels: Record<string, string>; onSelect?: (status: string) => void
}) {
  const total = rows.reduce((sum, row) => sum + row.count, 0)
  return (
    <details className="report-breakdown">
      <summary>{title}</summary>
      <ul className="report-status-list" role="list">
        {rows.map(({ status, count }) => (
          <li key={status}>
            <span>{labels[status] ?? status}</span>
            <span className="report-bar" aria-hidden="true">
              <span style={{ width: `${total ? count / total * 100 : 0}%` }} />
            </span>
            <strong>{onSelect ? <CaseCount status={status} count={count} onSelect={onSelect} /> : count}</strong>
          </li>
        ))}
      </ul>
    </details>
  )
}

function ReportOverview({ report, department, onShowDeadlines }: {
  report: AdminReport; department: string; onShowDeadlines: () => void
}) {
  const [selection, setSelection] = useState({ status: '', revision: 0 })
  const trigger = useRef<HTMLElement | null>(null)

  function showCases(next: string) {
    trigger.current = document.activeElement as HTMLElement
    setSelection({ status: next, revision: selection.revision + 1 })
  }

  const taskCount = (status: string) => report.taskStatuses.find((row) => row.status === status)?.count ?? 0
  const totalTasks = report.taskStatuses.reduce((sum, row) => sum + row.count, 0)
  const grievanceCount = (status: string) => report.grievanceStatuses.find((row) => row.status === status)?.count ?? 0
  const resolved = grievanceCount('Resolved')
  const closed = grievanceCount('Closed')
  const open = report.grievanceStatuses.reduce((sum, row) => sum + row.count, 0) - resolved - closed - grievanceCount('Cancelled')

  return (
    <>
    <div className="report-overview">
      <section className="directory-card report-summary-card" aria-labelledby="report-deadline-summary">
        <h2 id="report-deadline-summary">Compliance deadlines</h2>
        <dl className="report-metrics">
          <div className={report.deadlineSummary.overdue ? 'report-metric-alert' : undefined}>
            <dt>Overdue</dt><dd>{report.deadlineSummary.overdue}</dd>
          </div>
          <div><dt>Due within 7 days</dt><dd>{report.deadlineSummary.dueNext7}</dd></div>
        </dl>
        <button type="button" className="report-deadline-link" aria-haspopup="dialog"
          onClick={onShowDeadlines}>View deadline list</button>
      </section>
      <section className="directory-card report-summary-card" aria-labelledby="report-tasks-heading">
        <h2 id="report-tasks-heading">Task progress</h2>
        <dl className="report-metrics">
          <div><dt>Completed</dt><dd>{taskCount('Completed')} <small>of {totalTasks}</small></dd></div>
          <div><dt>Awaiting review</dt><dd>{taskCount('AwaitingReview')}</dd></div>
        </dl>
        <StatusBreakdown title="All task statuses" rows={report.taskStatuses} labels={taskStatusLabels} />
      </section>
      <section className="directory-card report-summary-card" aria-labelledby="report-grievances-heading">
        <h2 id="report-grievances-heading">Grievance resolution</h2>
        <dl className="report-metrics">
          <div><dt>Open</dt><dd><CaseCount status="Open" count={open} onSelect={showCases} /></dd></div>
          <div><dt>Resolved</dt><dd><CaseCount status="Resolved" count={resolved} onSelect={showCases} /></dd></div>
          <div><dt>Closed</dt><dd><CaseCount status="Closed" count={closed} onSelect={showCases} /></dd></div>
        </dl>
        <StatusBreakdown title="All grievance statuses" rows={report.grievanceStatuses} labels={grievanceLabels} onSelect={showCases} />
      </section>
    </div>
    {selection.status && <GrievanceReport key={selection.revision} status={selection.status} department={department} onClose={() => {
      setSelection({ ...selection, status: '' })
      trigger.current?.focus()
    }} />}
    </>
  )
}

function DeadlineList({ report }: { report: AdminReport }) {
  return (
    <ul className="report-deadline-list" role="list">
      {report.deadlines.rows.map((row) => (
        <li className="report-deadline" key={row.id}>
          <div className="report-deadline-title">
            <h3>{row.title}</h3>
            <p>{row.department}</p>
          </div>
          <div className="report-deadline-due">
            <span>Due <time dateTime={row.dueDate}>{formatDueDate(row.dueDate)}</time></span>
            {row.dueDate < report.asOf && <span className="report-overdue">Overdue</span>}
          </div>
          <div><span className="sr-only">Task status: </span><span className="user-status">{taskStatusLabels[row.status] ?? row.status}</span></div>
        </li>
      ))}
    </ul>
  )
}

export function ReportingDashboard() {
  const heading = useRef<HTMLHeadingElement>(null)
  const deadlineDialog = useRef<HTMLDialogElement>(null)
  const [asOf, setAsOf] = useState(localDate)
  const [department, setDepartment] = useState('')
  const [filter, setFilter] = useState<DeadlineFilter>('all')
  const [page, setPage] = useState(1)
  const [attempt, setAttempt] = useState(0)
  const [departments, setDepartments] = useState<AdminReport['departments']>([])
  const [result, setResult] = useState<{ key: string; report?: AdminReport; error?: string }>()
  const key = `${asOf}:${department}:${filter}:${page}:${attempt}`
  const report = result?.key === key ? result.report : undefined
  const error = result?.key === key ? result.error : undefined

  useEffect(() => { heading.current?.focus() }, [])
  useEffect(() => {
    const controller = new AbortController()
    getAdminReport(asOf, department, filter, page, controller.signal).then(
      (data) => {
        if (!controller.signal.aborted) {
          setDepartments(data.departments)
          setResult({ key, report: data })
        }
      },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setResult({ key, error: failure instanceof Error ? failure.message : 'Couldn’t load the report.' })
        }
      },
    )
    return () => controller.abort()
  }, [asOf, department, filter, page, key])

  return (
    <div className="reporting-dashboard">
      <header className="directory-heading">
        <h1 ref={heading} tabIndex={-1}>Reporting dashboard</h1>
        <div className="report-controls">
          <div className="report-field">
            <label htmlFor="report-department">Department</label>
            <select id="report-department" value={department} onChange={(event) => { setDepartment(event.target.value); setPage(1) }}>
              <option value="">All departments</option>
              <option value="unassigned">Unassigned grievances</option>
              {departments.map((item) => <option value={item.id} key={item.id}>{item.name}</option>)}
            </select>
          </div>
          <button className="secondary-button" type="button" onClick={() => {
            setAsOf(localDate())
            setAttempt((value) => value + 1)
          }}>Refresh report</button>
        </div>
      </header>
      {error ? <p className="notice" role="alert">{error}</p> : !report ? <p className="directory-state" role="status">Loading report…</p> : (
        <ReportOverview report={report} department={department} onShowDeadlines={() => deadlineDialog.current?.showModal()} />
      )}
      <dialog ref={deadlineDialog} className="user-dialog report-deadlines" aria-labelledby="report-deadlines-heading">
        <div className="directory-tools">
          <div>
            <h2 id="report-deadlines-heading">Deadline list</h2>
            {report && <p>Tasks awaiting owner action as of <time dateTime={report.asOf}>{formatDueDate(report.asOf)}</time>.</p>}
          </div>
          <button type="button" className="secondary-button" onClick={() => deadlineDialog.current?.close()}>Close</button>
        </div>
        <div className="directory-tools report-deadline-controls">
          <div className="report-field">
            <label htmlFor="report-deadline-filter">Deadline filter</label>
            <select id="report-deadline-filter" value={filter} onChange={(event) => { setFilter(event.target.value as DeadlineFilter); setPage(1) }}>
              <option value="all">All deadlines</option>
              <option value="overdue">Overdue</option>
              <option value="next7">Due within 7 days</option>
            </select>
          </div>
        </div>
        {error ? <p className="notice" role="alert">{error}</p>
          : !report ? <p className="directory-state" role="status">Loading deadlines…</p>
          : report.deadlines.rows.length === 0 ? <p className="directory-state" role="status">No deadlines match this selection.</p> : (
          <>
            <DeadlineList report={report} />
            <div className="report-pagination">
              <span>{(report.deadlines.page - 1) * report.deadlines.pageSize + 1}–{(report.deadlines.page - 1) * report.deadlines.pageSize + report.deadlines.rows.length} of {report.deadlines.total} deadlines</span>
              {report.deadlines.lastPage > 1 && <div className="directory-actions">
                <button className="secondary-button" type="button" disabled={report.deadlines.page === 1}
                  onClick={() => setPage(report.deadlines.page - 1)}>Previous</button>
                <button className="secondary-button" type="button" disabled={report.deadlines.page === report.deadlines.lastPage}
                  onClick={() => setPage(report.deadlines.page + 1)}>Next</button>
              </div>}
            </div>
          </>
        )}
      </dialog>
    </div>
  )
}
