import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { getDeadlineSettings, saveDeadlineSettings } from './api'
import type { DeadlineSettings } from './api'
import './workflow-settings.css'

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
      {error && !settings && <p className="notice" role="alert">{error}</p>}
      {!settings ? !error && <p className="directory-state" role="status">Loading deadline settings…</p> : (
        <>
          <form className="workflow-deadline-form" onSubmit={save}>
            <div className="workflow-settings-grid">
              <fieldset className="directory-card workflow-card workflow-fieldset" disabled={busy}>
                <legend>Compliance reminders</legend>
                <p className="field-hint">Task owners receive reminders before their tasks are due.</p>
                <div className="field">
                  <label htmlFor="reminder-days">Days before a compliance deadline</label>
                  <input id="reminder-days" type="number" name="days" min={0} max={90} defaultValue={settings.policy.complianceReminderDays} required />
                </div>
                <div className="field">
                  <label htmlFor="deadline-time-zone">Compliance calendar time zone</label>
                  <select id="deadline-time-zone" name="timeZone" defaultValue={settings.policy.timeZoneId} required
                    aria-describedby="deadline-zone-hint">
                    {settings.timeZones.map((zone) => <option key={zone} value={zone}>{zone}</option>)}
                  </select>
                  <p id="deadline-zone-hint" className="field-hint">Used to determine when compliance reminders and escalations are due.</p>
                </div>
              </fieldset>
              <fieldset className="directory-card workflow-card workflow-fieldset" disabled={busy}>
                <legend>Grievance deadlines</legend>
                <p className="field-hint">Both targets are measured from the time the grievance is submitted.</p>
                <div className="field">
                  <label htmlFor="ack-hours">Grievance acknowledgment target (hours)</label>
                  <input id="ack-hours" type="number" name="acknowledgment" min={1} max={8760} defaultValue={settings.policy.acknowledgmentHours} required />
                </div>
                <div className="field">
                  <label htmlFor="resolution-hours">Grievance resolution target (hours)</label>
                  <input id="resolution-hours" type="number" name="resolution" min={1} max={8760} defaultValue={settings.policy.resolutionHours} required
                    aria-describedby="deadline-resolution-hint" />
                  <p id="deadline-resolution-hint" className="field-hint">Use at least as many hours as the acknowledgment target.</p>
                </div>
              </fieldset>
            </div>
            <div className="workflow-save">
              <p className="field-hint">Missed deadlines and targets go to the department’s escalation contact when email delivery is enabled.</p>
              <button type="submit" disabled={busy} className="primary-button">{busy ? 'Saving…' : 'Save deadline settings'}</button>
            </div>
            {notice && <p className="directory-success" role="status">{notice}</p>}
            {error && <p className="notice" role="alert">{error}</p>}
          </form>
          <section className="directory-card workflow-card" aria-labelledby="deadline-deliveries">
            <div className="directory-tools"><div><h2 id="deadline-deliveries">Recent email delivery</h2>
              <p>{settings.emailEnabled ? 'Email delivery is enabled.' : 'Email delivery is off. Configure DeadlineEmail on the server to enable it.'}</p>
            </div></div>
            {settings.deliveries.length === 0 ? <p className="directory-state">No delivery attempts yet.</p> : (
              <ul className="workflow-records" role="list">
                {settings.deliveries.map((item) => (
                  <li className="workflow-record" key={`${item.kind}:${item.reference}:${item.occurrence}`}>
                    <div>
                      <h3>{deliveryLabels[item.kind] ?? item.kind}</h3>
                      <p className="directory-email">Record <code>{item.reference}</code></p>
                    </div>
                    <div className="workflow-delivery-status">
                      <span className={item.sentAt ? 'user-status active' : 'user-status'}>
                        {item.sentAt ? 'Sent' : 'Unsent'} · {item.attempts} {item.attempts === 1 ? 'attempt' : 'attempts'}
                      </span>
                      <p className="directory-email">Last attempt <time dateTime={item.lastAttemptAt}>{dateTime.format(new Date(item.lastAttemptAt))}</time></p>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </>
      )}
    </>
  )
}
