import { useEffect, useRef, useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { readJsonResponse, writeWithCsrf } from '../../shared/api'
import type { CatalogEntry } from './api'

import type { Entry } from './rosterExcel'
const denied = 'You need System Administrator access to manage the student roster.'

export function StudentRoster() {
  const heading = useRef<HTMLHeadingElement>(null)
  const [students, setStudents] = useState<Entry[] | null>(null)
  const [departments, setDepartments] = useState<CatalogEntry[]>([])
  const [query, setQuery] = useState('')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [exporting, setExporting] = useState(false)
  const [exportError, setExportError] = useState('')
  const [importing, setImporting] = useState(false)
  const [editing, setEditing] = useState(false)
  const [revision, setRevision] = useState(0)

  useEffect(() => { heading.current?.focus() }, [])
  useEffect(() => {
    const controller = new AbortController()
    const init = { cache: 'no-store' as const, signal: controller.signal }
    Promise.all([
      fetch('/api/admin/student-roster', init).then((response) => readJsonResponse<Entry[]>(response, denied)),
      fetch('/api/admin/departments', init).then((response) => readJsonResponse<CatalogEntry[]>(response, denied)),
    ]).then(([list, units]) => {
      if (controller.signal.aborted) return
      setStudents(list)
      setDepartments(units)
      setError('')
    }).catch((failure: unknown) => {
      if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load the student roster.')
    })
    return () => controller.abort()
  }, [revision])

  async function exportRoster() {
    setExporting(true)
    setExportError('')
    try {
      const { downloadRoster } = await import('./rosterExcel')
      const response = await fetch('/api/admin/student-roster', { cache: 'no-store' })
      await downloadRoster(await readJsonResponse<Entry[]>(response, denied))
    } catch (failure) {
      setExportError(failure instanceof Error ? failure.message : 'Could not export the student roster.')
    } finally {
      setExporting(false)
    }
  }

  const match = query.trim().toLowerCase()
  const visible = students?.filter((student) => [String(student.studentNumber), student.displayName, student.email, student.departmentName]
    .some((value) => value.toLowerCase().includes(match)))

  return (
    <>
      <header className="directory-heading">
        <div><h1 ref={heading} tabIndex={-1}>Student roster</h1><p>Register college-issued student IDs for grievance submission and tracking.</p></div>
        <div className="directory-actions">
          <button className="secondary-button" type="button" disabled={students === null || exporting}
            onClick={exportRoster}>{exporting ? 'Exporting…' : 'Export to Excel'}</button>
          <button className="secondary-button" type="button" disabled={!departments.length}
            onClick={() => setImporting(true)}>Import Excel</button>
          <button className="primary-button" type="button" disabled={!departments.length}
            onClick={() => setEditing(true)}>Add student</button>
        </div>
      </header>
      {exportError && <p className="notice" role="alert">{exportError}</p>}
      {notice && <p className="directory-success" role="status">{notice}</p>}
      {error && <div><p className="notice" role="alert">{error}</p>
        <button className="secondary-button" type="button" onClick={() => setRevision((value) => value + 1)}>Retry</button>
      </div>}
      {students === null ? !error && <p className="directory-state" role="status">Loading student roster…</p> : (
        <section className="directory-card" aria-labelledby="roster-list-heading">
          <div className="directory-tools">
            <div><h2 id="roster-list-heading">Registered students</h2><p>{visible?.length ?? 0} of {students.length}</p></div>
            <label className="directory-search">
              <span className="sr-only">Search student roster</span>
              <input type="search" placeholder="Search ID, name, or email" value={query} onChange={(event) => setQuery(event.target.value)} />
            </label>
          </div>
          {departments.length === 0 && <p className="directory-state">Create a department before adding students.</p>}
          {!visible?.length ? <p className="directory-state">{match ? 'No matching students.' : 'No students on the roster yet.'}</p> : (
            <div className="directory-table-wrap" role="region" aria-label="Registered students table" tabIndex={0}>
              <table className="directory-table department-table">
                <thead><tr><th scope="col">Student ID</th><th scope="col">Name</th><th scope="col">Email</th><th scope="col">Department</th></tr></thead>
                <tbody>{visible.map((student) => <tr key={student.studentNumber}>
                  <th scope="row">{student.studentNumber}</th><td>{student.displayName}</td><td>{student.email}</td><td>{student.departmentName}</td>
                </tr>)}</tbody>
              </table>
            </div>
          )}
        </section>
      )}
      {importing && <FormDialog title="Import Excel" submitLabel="Import students" busyLabel="Importing…"
        description="Use Student ID, Name, Email and Department in row 1 of the first sheet."
        onClose={() => setImporting(false)} onSubmit={async (fields) => {
          const file = fields.get('workbook')
          if (!(file instanceof File)) throw new Error('Select an Excel workbook.')
          const { readRoster } = await import('./rosterExcel')
          const rows = await readRoster(file, departments)
          const result = await readJsonResponse<{ count: number }>(
            await writeWithCsrf('/api/admin/student-roster/import', rows), denied)
          setQuery('')
          setNotice('Students imported: ' + result.count)
          setRevision((value) => value + 1)
        }}>
        <div className="field">
          <button type="button" className="secondary-button" onClick={async () => {
            const { downloadTemplate } = await import('./rosterExcel')
            await downloadTemplate(departments)
          }}>Download Excel template</button>
          <p className="field-hint">Use text for Student ID to preserve leading zeros. Duplicate IDs or emails stop the import.</p>
          <label htmlFor="roster-file">Excel workbook (.xlsx, up to 5 MB)</label>
          <input type="file" id="roster-file" name="workbook" accept=".xlsx" required />
        </div>
      </FormDialog>}
      {editing && <FormDialog title="Add student" submitLabel="Add student" onClose={() => setEditing(false)}
        onSubmit={async (fields) => {
          const saved = await readJsonResponse<Entry>(await writeWithCsrf('/api/admin/student-roster', {
            displayName: String(fields.get('displayName') ?? ''),
            studentNumber: String(fields.get('studentNumber') ?? ''),
            email: String(fields.get('email') ?? ''),
            departmentId: String(fields.get('department') ?? ''),
          }), denied)
          setStudents((current) => [...(current ?? []), saved].sort((a, b) => a.studentNumber.localeCompare(b.studentNumber)))
          setQuery('')
          setNotice(saved.displayName + ' added with student ID ' + saved.studentNumber + '.')
        }}>
        <div className="field"><label htmlFor="roster-student-number">College-issued student ID</label>
          <input id="roster-student-number" name="studentNumber" maxLength={64} required /></div>
        <div className="field"><label htmlFor="roster-name">Student name</label>
          <input id="roster-name" name="displayName" maxLength={200} required /></div>
        <div className="field"><label htmlFor="roster-email">Registered email</label>
          <input id="roster-email" name="email" type="email" maxLength={254} required /></div>
        <div className="field"><label htmlFor="roster-department">Department</label>
          <select id="roster-department" name="department" required>
            <option value="">Choose a department</option>
            {departments.map((department) => <option key={department.id} value={department.id}>{department.name}</option>)}
          </select>
        </div>
      </FormDialog>}
    </>
  )
}
