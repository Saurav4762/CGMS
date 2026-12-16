import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { getDeadlineSettings, saveDeadlineSettings } from './api'
import type { DeadlineSettings } from './api'

const dateTime = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })
const deliveryLabels: Record<string, string> = {
  ComplianceReminder: 'Compliance reminder',
  ComplianceOverdue: 'Compliance escalation',
  GrievanceAcknowledgmentOverdue: 'Missed acknowledgment target',
  GrievanceResolutionOverdue: 'Missed resolution target',
}

export function WorkflowDeadlines() {
  const heading = useRef<HTMLHeadingElement>(null)
  const [settings, setSettings] = useState<DeadlineSettings | null>(null)
  const [attempt, setAttempt] = useState(0)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => { heading.current?.focus() }, [])
  useEffect(() => {
    const controller = new AbortController()
    getDeadlineSettings(controller.signal).then(
      (data) => { if (!controller.signal.aborted) setSettings(data) },
      (failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load workflow deadlines.')
      },
    )
    return () => controller.abort()
  }, [attempt])

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const fields = new FormData(event.currentTarget)
    setBusy(true)
    setError('')
    setNotice('')
    try {
      const policy = await saveDeadlineSettings({
        complianceReminderDays: Number(fields.get('days')),
        acknowledgmentHours: Number(fields.get('acknowledgment')),
        resolutionHours: Number(fields.get('resolution')),
        timeZoneId: String(fields.get('timeZone') ?? ''),
      })
      setSettings((current) => current && { ...current, policy })
      setNotice('Saved deadline settings.')
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Couldn’t save deadline settings.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>Workflow deadlines</h1>
          <p>Set compliance reminders and grievance targets for the organization.</p>
        </div>
        <button type="button" className="secondary-button" disabled={busy || (!settings && !error)} onClick={() => {
          setSettings(null)
          setError('')
          setNotice('')
          setAttempt((current) => current + 1)
        }}>Refresh</button>
      </header>
      {notice && <p className="directory-success" role="status">{notice}</p>}
      {error && <p className="notice" role="alert">{error}</p>}
      {!settings ? !error && <p className="directory-state" role="status">Loading deadline settings…</p> : (
        <>
          <section className="directory-card grievance-detail" aria-labelledby="target-settings">
            <div className="grievance-detail-section">
              <h2 id="target-settings">Reminder and target settings</h2>
              <p className="field-hint">Task owners receive upcoming reminders. Missed deadlines and grievance targets go to the department escalation contact.</p>
              <form onSubmit={save}>
                <fieldset className="dialog-fields" disabled={busy}>
                  <div className="field"><label htmlFor="reminder-days">Days before a compliance deadline</label>
                    <input id="reminder-days" type="number" name="days" min={0} max={90} defaultValue={settings.policy.complianceReminderDays} required /></div>
                  <div className="field"><label htmlFor="ack-hours">Grievance acknowledgment target (hours)</label>
                    <input id="ack-hours" type="number" name="acknowledgment" min={1} max={8760} defaultValue={settings.policy.acknowledgmentHours} required /></div>
                  <div className="field"><label htmlFor="resolution-hours">Grievance resolution target (hours)</label>
                    <input id="resolution-hours" type="number" name="resolution" min={1} max={8760} defaultValue={settings.policy.resolutionHours} required /></div>
                  <div className="field"><label htmlFor="deadline-time-zone">Compliance calendar time zone</label>
                    <input id="deadline-time-zone" name="timeZone" maxLength={100} defaultValue={settings.policy.timeZoneId} required /></div>
                  <div className="directory-actions"><button type="submit" className="primary-button">{busy ? 'Saving…' : 'Save deadline settings'}</button></div>
                </fieldset>
              </form>
            </div>
          </section>
          <section className="directory-card grievance-detail" aria-labelledby="deadline-deliveries">
            <div className="directory-tools"><div><h2 id="deadline-deliveries">Recent email delivery</h2>
              <p>{settings.emailEnabled ? 'Email delivery is enabled.' : 'Email delivery is off. Configure DeadlineEmail on the server to enable it.'}</p>
            </div></div>
            {settings.deliveries.length === 0 ? <p className="directory-state">No delivery attempts yet.</p> : (
              <div className="directory-table-wrap" role="region" aria-label="Recent delivery attempts" tabIndex={0}>
                <table className="directory-table department-table">
                  <thead><tr><th scope="col">Notice</th><th scope="col">Record</th><th scope="col">Status</th><th scope="col">Last attempt</th></tr></thead>
                  <tbody>{settings.deliveries.map((item) => (
                    <tr key={`${item.kind}:${item.reference}:${item.occurrence}`}>
                      <th scope="row">{deliveryLabels[item.kind] ?? item.kind}</th>
                      <td>{item.reference}</td><td>{item.sentAt ? 'Sent' : 'Unsent'} · {item.attempts} {item.attempts === 1 ? 'attempt' : 'attempts'}</td>
                      <td><time dateTime={item.lastAttemptAt}>{dateTime.format(new Date(item.lastAttemptAt))}</time></td>
                    </tr>
                  ))}</tbody>
                </table>
              </div>
            )}
          </section>
        </>
      )}
    </>
  )
}
