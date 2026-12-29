import { useEffect, useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { getGrievanceReview, reviewGrievance } from './grievanceReviewApi'
import type { GrievanceReviewDetails } from './grievanceReviewApi'
import { GrievanceTargetDate } from './GrievanceTargetDate'
import { GrievanceCaseHeader, GrievanceNextAction } from './GrievanceCaseHeader'
import { CaseAuditHistory } from './CaseAuditHistory'

const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

export function GrievanceReviewPanel({ reference, onDecided }: { reference: string; onDecided: (message: string) => void }) {
  const [details, setDetails] = useState<GrievanceReviewDetails | null>(null)
  const [error, setError] = useState('')
  const [decision, setDecision] = useState<'approve' | 'changes' | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    getGrievanceReview(reference, controller.signal).then(
      (value) => { if (!controller.signal.aborted) setDetails(value) },
      (failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load this proposal.')
      },
    )
    return () => controller.abort()
  }, [reference])

  if (!details) {
    return (
      <section id="selected-grievance" tabIndex={-1} className="directory-card grievance-detail-section" aria-labelledby="review-case-heading">
        <h2 id="review-case-heading">Case details</h2>
        {error ? <p className="notice" role="alert">{error}</p> : <p role="status">Loading proposal…</p>}
      </section>
    )
  }

  const item = details.case
  const approving = decision === 'approve'
  const action = approving ? 'Approve outcome' : 'Request changes'
  return (
    <section id="selected-grievance" tabIndex={-1} className="directory-card grievance-detail" aria-labelledby="review-case-heading">
      <GrievanceCaseHeader headingId="review-case-heading" subject={item.subject} reference={item.reference} status="Awaiting review" />
      <GrievanceNextAction hint="Read the proposed outcome below, then approve it or request changes.">
        <button className="secondary-button" type="button" onClick={() => setDecision('changes')}>Request changes</button>
        <button className="primary-button" type="button" onClick={() => setDecision('approve')}>Approve outcome</button>
      </GrievanceNextAction>
      <div className="grievance-detail-section">
        <h3>Proposed outcome</h3>
        <p className="case-description">{details.proposal}</p>
      </div>
      <div className="grievance-detail-section">
        <dl className="case-metadata">
          <div><dt>Department</dt><dd>{item.department ?? 'Unassigned'}</dd></div>
          <div><dt>Category</dt><dd>{item.category ?? 'Uncategorized'}</dd></div>
          <div><dt>Case officer</dt><dd>{item.officer}</dd></div>
          <div><dt>Proposal submitted</dt><dd><time dateTime={item.submittedAt}>{dateFormat.format(new Date(item.submittedAt))}</time></dd></div>
          <GrievanceTargetDate label="Resolution target" dueAt={details.targets.resolutionDueAt} />
        </dl>
      </div>
      <div className="grievance-detail-section">
        <h3>Grievance description</h3>
        <p className="case-description">{details.description}</p>
      </div>
      {details.notes.length > 0 && (
        <div className="grievance-detail-section">
          <h3>Investigation notes</h3>
          <ul className="investigation-entries">
            {details.notes.map((note) => <li key={note.id}>
              <strong>{note.author}</strong> · <time dateTime={note.createdAt}>{dateFormat.format(new Date(note.createdAt))}</time>
              <p className="case-description">{note.text}</p>
            </li>)}
          </ul>
        </div>
      )}
      <CaseAuditHistory endpoint="/api/grievance-reviews" reference={reference} />
      {decision && <FormDialog title={action} submitLabel={action} description={reference} onClose={() => setDecision(null)}
        onSubmit={async (fields) => {
          await reviewGrievance(item, approving, String(fields.get('feedback') ?? ''))
          onDecided(approving ? `Approved the outcome for ${reference}.` : `Returned ${reference} to the case officer.`)
        }}>
        <div className="field">
          <label htmlFor="grievance-review-feedback">{approving ? 'Feedback (optional)' : 'Changes needed'}</label>
          <textarea id="grievance-review-feedback" name="feedback" rows={5} maxLength={4000} required={!approving} />
          <p className="field-hint">{approving ? 'Approval marks this grievance Resolved.' : 'The case officer can use your feedback to revise the outcome.'}</p>
        </div>
      </FormDialog>}
    </section>
  )
}
