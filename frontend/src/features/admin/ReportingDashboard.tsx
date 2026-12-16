import { useEffect, useRef, useState } from 'react'
import { formatDueDate, taskStatusLabels } from '../compliance/taskPresentation'
import { getAdminReport } from './reportingApi'
import type { AdminReport, DeadlineFilter, StatusCount } from './reportingApi'
import './reporting.css'

const grievanceLabels: Record<string, string> = {
  Submitted: 'Submitted',
  Acknowledged: 'Acknowledged',
  Assigned: 'Assigned',
  Investigating: 'Investigating',
  AwaitingReview: 'Awaiting review',
  Resolved: 'Resolved',
  Closed: 'Closed',
}

function localDate() {
  const today = new Date()
  return [today.getFullYear(), String(today.getMonth() + 1).padStart(2, '0'), String(today.getDate()).padStart(2, '0')].join('-')
}

function StatusBreakdown({ id, title, rows, labels }: {
  id: string; title: string; rows: StatusCount[]; labels: Record<string, string>
}) {
  const total = rows.reduce((sum, row) => sum + row.count, 0)
  return (
    <section className="directory-card report-breakdown" aria-labelledby={id}>
      <header><h2 id={id}>{title}</h2><span>{total} total</span></header>
      <ul className="report-status-list">
        {rows.map(({ status, count }) => (
          <li key={status}>
            <span>{labels[status] ?? status}</span>
            <span className="report-bar" aria-hidden="true">
              <span style={{ width: `${total ? count / total * 100 : 0}%` }} />
            </span>
            <strong>{count}</strong>
          </li>
        ))}
      </ul>
    </section>
  )
}

export function ReportingDashboard() {
  const heading = useRef<HTMLHeadingElement>(null)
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

  const finalized = report?.grievanceStatuses.filter((item) => item.status === 'Resolved' || item.status === 'Closed')
    .reduce((sum, item) => sum + item.count, 0) ?? 0
  const openGrievances = (report?.grievanceStatuses.reduce((sum, item) => sum + item.count, 0) ?? 0) - finalized
  const awaitingReview = report?.taskStatuses.find((item) => item.status === 'AwaitingReview')?.count ?? 0

  return (
    <div className="reporting-dashboard">
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>Reporting dashboard</h1>
          <p>Compliance deadlines, task progress, and grievance resolution.</p>
        </div>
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
        <>
          <dl className="report-metrics" aria-label="Reporting summary">
            <div className={report.deadlineSummary.overdue ? 'report-metric report-metric-alert' : 'report-metric'}>
              <dt>Overdue tasks</dt><dd>{report.deadlineSummary.overdue}</dd>
            </div>
            <div className="report-metric"><dt>Due within 7 days</dt><dd>{report.deadlineSummary.dueNext7}</dd></div>
            <div className="report-metric"><dt>Tasks awaiting review</dt><dd>{awaitingReview}</dd></div>
            <div className="report-metric"><dt>Open grievances</dt><dd>{openGrievances}</dd></div>
          </dl>
          <div className="report-breakdowns">
            <StatusBreakdown id="report-tasks-heading" title="Compliance task status" rows={report.taskStatuses} labels={taskStatusLabels} />
            <StatusBreakdown id="report-grievances-heading" title="Grievance resolution" rows={report.grievanceStatuses} labels={grievanceLabels} />
          </div>
          <section className="directory-card report-deadlines" aria-labelledby="report-deadlines-heading">
            <div className="directory-tools">
              <div>
                <h2 id="report-deadlines-heading">Compliance deadlines</h2>
                <p>Based on <time dateTime={report.asOf}>{formatDueDate(report.asOf)}</time>. Shows tasks awaiting owner action.</p>
              </div>
              <div className="report-field">
                <label htmlFor="report-deadline-filter">Deadline filter</label>
                <select id="report-deadline-filter" value={filter} onChange={(event) => { setFilter(event.target.value as DeadlineFilter); setPage(1) }}>
                  <option value="all">All deadlines</option>
                  <option value="overdue">Overdue</option>
                  <option value="next7">Due within 7 days</option>
                </select>
              </div>
            </div>
            {report.deadlines.rows.length === 0 ? <p className="directory-state">No deadlines match this selection.</p> : (
              <>
                <div className="directory-table-wrap" role="region" aria-label="Deadline table" tabIndex={0}>
                  <table className="directory-table report-deadline-table">
                    <thead><tr><th scope="col">Obligation</th><th scope="col">Department</th><th scope="col">Due date</th><th scope="col">Task status</th></tr></thead>
                    <tbody>
                      {report.deadlines.rows.map((row) => (
                        <tr key={row.id}>
                          <th scope="row">{row.title}</th>
                          <td>{row.department}</td>
                          <td>
                            <time dateTime={row.dueDate}>{formatDueDate(row.dueDate)}</time>
                            {row.dueDate < report.asOf && <span className="report-overdue">Overdue</span>}
                          </td>
                          <td>{taskStatusLabels[row.status] ?? row.status}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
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
          </section>
        </>
      )}
    </div>
  )
}
