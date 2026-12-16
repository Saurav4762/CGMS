import { useEffect, useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { closeGrievance, getClosureCase, shareOutcome } from './grievanceClosureApi'
import type { ClosureDetails } from './grievanceClosureApi'

const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

export function GrievanceClosurePanel({ reference, onSaved }: { reference: string; onSaved: (message: string) => void }) {
  const [item, setItem] = useState<ClosureDetails | null>(null)
  const [error, setError] = useState('')
  const [showDialog, setShowDialog] = useState(false)

  useEffect(() => {
    const controller = new AbortController()
    getClosureCase(reference, controller.signal).then(
      (value) => { if (!controller.signal.aborted) setItem(value) },
      (failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load this case.')
      },
    )
    return () => controller.abort()
  }, [reference])

  if (!item) {
    return <section className="directory-card grievance-detail-section" aria-labelledby="closure-case-title">
      <h2 id="closure-case-title">Case details</h2>
      {error ? <p className="notice" role="alert">{error}</p> : <p role="status">Loading case details…</p>}
    </section>
  }

  const action = item.publication ? 'Close case' : 'Share outcome'
  return (
    <section className="directory-card grievance-detail" aria-labelledby="closure-case-title">
      <div className="grievance-detail-section">
        <div className="case-reference-line"><span className="case-reference">{reference}</span></div>
        <h2 id="closure-case-title">{item.subject}</h2>
        <dl className="case-metadata">
          <div><dt>Department</dt><dd>{item.department ?? 'Unassigned'}</dd></div>
          <div><dt>Category</dt><dd>{item.category ?? 'Uncategorized'}</dd></div>
          <div><dt>Approved</dt><dd><time dateTime={item.approvedAt}>{dateFormat.format(new Date(item.approvedAt))}</time></dd></div>
        </dl>
      </div>
      <div className="grievance-detail-section">
        <h3>Approved proposal (internal)</h3>
        <p className="case-description">{item.approvedProposal}</p>
      </div>
      {item.publication && (
        <div className="grievance-detail-section">
          <h3>Outcome shared with the filer</h3>
          <p className="case-description">{item.publication.message}</p>
          <p className="field-hint">Shared <time dateTime={item.publication.sharedAt}>{dateFormat.format(new Date(item.publication.sharedAt))}</time></p>
        </div>
      )}
      <div className="grievance-detail-section directory-actions">
        <button className="primary-button" type="button" onClick={() => setShowDialog(true)}>{action}</button>
      </div>
      {showDialog && <FormDialog title={action} submitLabel={action} description={reference} onClose={() => setShowDialog(false)}
        onSubmit={async (fields) => {
          if (item.publication) {
            await closeGrievance(item)
            onSaved(`Closed ${reference}.`)
          } else {
            await shareOutcome(item, String(fields.get('message') ?? ''))
            onSaved(`Shared the outcome for ${reference} with the filer.`)
          }
        }}>
        {item.publication ? <p className="field-hint">This marks the grievance Closed. The filer can still read the shared outcome.</p> : (
          <div className="field">
            <label htmlFor="grievance-closure-message">Outcome message for the filer</label>
            <textarea id="grievance-closure-message" name="message" rows={6} maxLength={4000} required
              aria-describedby="grievance-closure-hint" />
            <p className="field-hint" id="grievance-closure-hint">Write the message the filer will read in My grievances.</p>
          </div>
        )}
      </FormDialog>}
    </section>
  )
}
