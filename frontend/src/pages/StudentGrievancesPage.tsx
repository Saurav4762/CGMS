import { organizationSlug, tabFetch } from '../shared/tabSession'
import { useCallback, useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { getFilerWorkspace, studentGrievancesPath } from '../features/grievances/api'
import { useSessionTimeout } from '../features/auth/useSessionTimeout'
import type { FilerWorkspace } from '../features/grievances/api'
import { GrievanceStatusBadge } from '../features/grievances/GrievanceCaseHeader'
import { GrievanceCaseDetails } from '../features/grievances/GrievanceCaseDetails'
import { readJsonResponse, writeWithCsrf } from '../shared/api'
import { AccessLayout } from '../widgets/AccessLayout'
import { GrievanceSubmissionPage } from './GrievanceSubmissionPage'
import './grievances.css'

const studentSessionChannel = 'cgms-student-session:' + (organizationSlug ?? 'default')

export function StudentGrievancesPage({ onExit }: { onExit: () => void }) {
  const [workspace, setWorkspace] = useState<FilerWorkspace | null>(null)
  const [loading, setLoading] = useState(true)
  const [studentId, setStudentId] = useState('')
  const [awaiting, setAwaiting] = useState(false)
  const [code, setCode] = useState('')
  const [busy, setBusy] = useState(false)
  const [submitting, setSubmitting] = useState(false)
  const [selected, setSelected] = useState('')
  const [notice, setNotice] = useState('')
  const [error, setError] = useState('')
  const [revision, setRevision] = useState(0)
  const workspaceRequest = useRef<AbortController | null>(null)
  const channel = useRef<BroadcastChannel | null>(null)

  const showVerification = useCallback(() => {
    workspaceRequest.current?.abort()
    setWorkspace(null)
    setLoading(false)
    setAwaiting(false)
    setStudentId('')
    setCode('')
    setSelected('')
    setSubmitting(false)
    setNotice('Student session ended.')
    setError('')
  }, [])

  useSessionTimeout(workspace !== null, showVerification, studentGrievancesPath)

  useEffect(() => {
    if (typeof BroadcastChannel === 'undefined') return
    const events = new BroadcastChannel(studentSessionChannel)
    channel.current = events
    events.onmessage = (event) => {
      if (event.data === 'signed-out') showVerification()
    }
    return () => {
      events.close()
      channel.current = null
    }
  }, [showVerification])

  useEffect(() => {
    const controller = new AbortController()
    workspaceRequest.current = controller
    tabFetch(studentGrievancesPath, { cache: 'no-store', signal: controller.signal })
      .then((response) => response.status === 401 ? null : readJsonResponse<FilerWorkspace>(response, 'Verify your student email to continue.'))
      .then((result) => {
        if (controller.signal.aborted) return
        setWorkspace(result)
        if (!result) setAwaiting(false)
      })
      .catch((failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load student grievances.')
      })
      .finally(() => { if (!controller.signal.aborted) setLoading(false) })
    return () => {
      controller.abort()
      if (workspaceRequest.current === controller) workspaceRequest.current = null
    }
  }, [revision])

  async function verify(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    setError('')
    setNotice('')
    setBusy(true)
    try {
      if (awaiting) {
        const response = await writeWithCsrf(studentGrievancesPath + '/verify-code', { studentId, code })
        if (!response.ok) await readJsonResponse(response, 'Couldn’t verify your email.')
        const controller = new AbortController()
        workspaceRequest.current?.abort()
        workspaceRequest.current = controller
        const data = await getFilerWorkspace(controller.signal, studentGrievancesPath)
        if (!controller.signal.aborted) setWorkspace(data)
        setCode('')
      } else {
        const result = await readJsonResponse<{ message: string }>(
          await writeWithCsrf(studentGrievancesPath + '/request-code', { studentId }), 'Couldn’t request a verification code.',
        )
        setNotice(result.message)
        setAwaiting(true)
      }
    } catch (failure) {
      if (failure instanceof DOMException && failure.name === 'AbortError') return
      setError(failure instanceof Error ? failure.message : 'Couldn’t verify your student ID.')
    } finally { setBusy(false) }
  }

  async function endSession() {
    if (busy) return
    setBusy(true)
    try {
      const response = await writeWithCsrf(studentGrievancesPath + '/sign-out')
      if (!response.ok) await readJsonResponse(response, 'Couldn’t end the student session.')
      showVerification()
      channel.current?.postMessage('signed-out')
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Couldn’t end the student session.')
    } finally { setBusy(false) }
  }

  if (!workspace) return (
    <AccessLayout>
      <h1 id="access-heading">Student grievances</h1>
      <p className="intro">Verify the email on your student roster record to submit or track a grievance.</p>
      {loading ? <p role="status">Checking student session…</p> : (
        <form className="sign-in-form" onSubmit={verify}>
          <div className="field"><label htmlFor="student-number">Student ID</label>
            <input id="student-number" value={studentId} onChange={(event) => setStudentId(event.target.value)}
              maxLength={64} autoCapitalize="none" spellCheck={false} required readOnly={awaiting || busy} /></div>
          {awaiting && <div className="field"><label htmlFor="student-code">Verification code</label>
            <input id="student-code" value={code} onChange={(event) => setCode(event.target.value)}
              autoComplete="one-time-code" inputMode="numeric" pattern="[0-9]{6}" maxLength={6} required readOnly={busy} /></div>}
          {notice && <p className="field-hint" role="status">{notice}</p>}
          {error && <p className="notice" role="alert">{error}</p>}
          <button className="primary-button" type="submit" disabled={busy}>{awaiting ? 'Verify code' : 'Send code'}</button>
          {awaiting && <button className="secondary-button" type="button" disabled={busy} onClick={() => {
            setAwaiting(false); setCode(''); setNotice(''); setError('')
          }}>Request another code or change ID</button>}
          <button className="secondary-button" type="button" onClick={onExit}>Return to staff portal</button>
        </form>
      )}
    </AccessLayout>
  )

  const active = workspace.cases.find((item) => item.reference === selected) ?? workspace.cases[0]
  return (
    <main className="student-portal admin-main">
      <header className="directory-heading">
        <h1>My student grievances</h1>
        <div className="directory-actions">
          <button type="button" className="secondary-button" disabled={busy} onClick={() => { void endSession() }}>End student session</button>
          {!submitting && <button type="button" className="primary-button" onClick={() => { setNotice(''); setSubmitting(true) }}>Submit grievance</button>}
        </div>
      </header>
      {error && <p className="notice" role="alert">{error}</p>}
      {notice && <p className="directory-success" role="status">{notice}</p>}
      {submitting ? <GrievanceSubmissionPage endpoint={studentGrievancesPath} categoryRoutes={workspace.categoryRoutes} departments={workspace.departments} allowsUnassigned={false}
        onCancel={() => setSubmitting(false)} onSubmitted={(receipt) => {
          setSelected(receipt.reference)
          setNotice('Your case reference is ' + receipt.reference + '.')
          setWorkspace((previous) => previous && ({ ...previous, cases: [receipt, ...previous.cases.filter((item) => item.reference !== receipt.reference)] }))
          setSubmitting(false)
          setRevision((value) => value + 1)
        }} /> : (
        <div className="grievances-layout">
          <section className="directory-card" aria-labelledby="student-cases-heading">
            <div className="directory-tools"><h2 id="student-cases-heading">Cases</h2>
              <button type="button" className="secondary-button" onClick={() => { setError(''); setRevision((value) => value + 1) }}>Refresh status</button></div>
            {!workspace.cases.length ? <p className="directory-state">You have no grievances yet.</p> : (
              <ul className="case-list">
                {workspace.cases.map((item) => <li key={item.reference}>
                  <button className="case-list-item" type="button" aria-pressed={active?.reference === item.reference}
                    onClick={() => setSelected(item.reference)}>
                    <span className="case-list-title">{item.subject}</span>
                    <span className="case-list-meta">{item.reference}</span>
                    <GrievanceStatusBadge status={item.status} />
                  </button>
                </li>)}
              </ul>
            )}
          </section>
          {active && <GrievanceCaseDetails key={active.reference + ':' + revision} reference={active.reference} endpoint={studentGrievancesPath} />}
        </div>
      )}
    </main>
  )
}
