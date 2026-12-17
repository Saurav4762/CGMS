import { useEffect, useRef, useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { readJsonResponse, writeWithCsrf } from '../../shared/api'
import type { CatalogEntry } from './api'

type Entry = { studentNumber: number; displayName: string; email: string; departmentId: string; departmentName: string }
const denied = 'You need System Administrator access to manage the student roster.'

export function StudentRoster() {
  const heading = useRef<HTMLHeadingElement>(null)
  const [students, setStudents] = useState<Entry[] | null>(null)
  const [departments, setDepartments] = useState<CatalogEntry[]>([])
  const [query, setQuery] = useState('')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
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

  const match = query.trim().toLowerCase()
  const visible = students?.filter((student) => [String(student.studentNumber), student.displayName, student.email, student.departmentName]
    .some((value) => value.toLowerCase().includes(match)))

  return (
    <>
      <header className="directory-heading">
        <div><h1 ref={heading} tabIndex={-1}>Student roster</h1><p>Create student IDs for grievance submission and tracking.</p></div>
        <button className="primary-button" type="button" disabled={departments.length === 0} onClick={() => setEditing(true)}>Add student</button>
      </header>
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
      {editing && <FormDialog title="Add student" submitLabel="Generate student ID" onClose={() => setEditing(false)}
        onSubmit={async (fields) => {
          const saved = await readJsonResponse<Entry>(await writeWithCsrf('/api/admin/student-roster', {
            displayName: String(fields.get('displayName') ?? ''),
            email: String(fields.get('email') ?? ''),
            departmentId: String(fields.get('department') ?? ''),
          }), denied)
          setStudents((current) => [...(current ?? []), saved].sort((a, b) => a.studentNumber - b.studentNumber))
          setQuery('')
          setNotice('Student ID ' + saved.studentNumber + ' assigned to ' + saved.displayName + '.')
        }}>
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
