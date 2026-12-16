import { useEffect, useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { getInvestigation, investigationStatus, saveInvestigationEntry } from './caseOfficerApi'
import type { CaseInvestigation } from './caseOfficerApi'
import { GrievanceCaseHeader, GrievanceNextAction } from './GrievanceCaseHeader'
import { GrievanceTargetDate } from './GrievanceTargetDate'

const timeFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

const investigationNextAction = {
  Assigned: 'Record an investigation note or submit a proposed outcome when ready.',
  Investigating: 'Add any remaining notes or propose an outcome for review.',
  AwaitingReview: 'The grievance reviewer will decide on your proposed outcome.',
  Resolved: 'The reviewer will share the outcome and close the case.',
  Closed: 'This case is complete.',
}

export function CaseInvestigationPanel({ reference, onSaved }: { reference: string; onSaved: (message: string) => void }) {
  const [details, setDetails] = useState<CaseInvestigation | null>(null)
  const [error, setError] = useState('')
  const [editor, setEditor] = useState<'notes' | 'outcomes' | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    getInvestigation(reference, controller.signal).then(
      (result) => { if (!controller.signal.aborted) setDetails(result) },
      (failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load this case.')
      },
    )
    return () => controller.abort()
  }, [reference])

  if (!details) {
    return (
      <section id="selected-grievance" tabIndex={-1} className="directory-card grievance-detail-section" aria-labelledby="investigation-title">
        <h2 id="investigation-title">Case details</h2>
        {error ? <p className="notice" role="alert">{error}</p> : <p role="status">Loading case details…</p>}
      </section>
    )
  }

  const item = details.case
  const canEdit = item.status === 'Assigned' || item.status === 'Investigating'
  const proposing = editor === 'outcomes'
  const notesFirst = item.status === 'Assigned'
  const latestProposal = details.proposals[0]
  const changesRequested = item.status === 'Investigating' &&
    details.reviews.some((review) => review.proposalId === latestProposal?.id && !review.approved)
  const nextAction = changesRequested ? 'Read the reviewer’s feedback under Proposed outcomes, then submit a revised outcome.'
    : investigationNextAction[item.status]
  return (
    <section id="selected-grievance" tabIndex={-1} className="directory-card grievance-detail" aria-labelledby="investigation-title">
      <GrievanceCaseHeader headingId="investigation-title" subject={item.subject} reference={item.reference} status={investigationStatus[item.status]} />
      <GrievanceNextAction hint={nextAction}>
        {canEdit && <>
          <button className={notesFirst ? 'primary-button' : 'secondary-button'} type="button" onClick={() => setEditor('notes')}>Add investigation note</button>
          <button className={notesFirst ? 'secondary-button' : 'primary-button'} type="button" onClick={() => setEditor('outcomes')}>Propose outcome</button>
        </>}
      </GrievanceNextAction>
      <div className="grievance-detail-section">
        <dl className="case-metadata">
          <div><dt>Department</dt><dd>{item.department ?? 'Unassigned'}</dd></div>
          <div><dt>Category</dt><dd>{item.category ?? 'Uncategorized'}</dd></div>
          <div><dt>Submitted</dt><dd><time dateTime={item.submittedAt}>{timeFormat.format(new Date(item.submittedAt))}</time></dd></div>
          <GrievanceTargetDate label="Resolution target" dueAt={details.targets.resolutionDueAt} />
        </dl>
      </div>
      <div className="grievance-detail-section">
        <h3>Description</h3>
        <p className="case-description">{details.description}</p>
      </div>
      <div className="grievance-detail-section">
        <h3>Internal investigation notes</h3>
        {details.notes.length === 0 ? <p className="case-description">No notes yet.</p> : (
          <ul className="investigation-entries">
            {details.notes.map((note) => (
              <li key={note.id}>
                <strong>{note.author}</strong> · <time dateTime={note.createdAt}>{timeFormat.format(new Date(note.createdAt))}</time>
                <p className="case-description">{note.text}</p>
              </li>
            ))}
          </ul>
        )}
      </div>
      {details.proposals.length > 0 && (
        <div className="grievance-detail-section">
          <h3>Proposed outcomes</h3>
          <ul className="investigation-entries">
            {details.proposals.map((proposal) => {
              const review = details.reviews.find((entry) => entry.proposalId === proposal.id)
              return <li key={proposal.id}>
                <strong>{proposal.author}</strong> · <time dateTime={proposal.submittedAt}>{timeFormat.format(new Date(proposal.submittedAt))}</time>
                <p className="case-description">{proposal.text}</p>
                {review && <div className="case-description">
                  <strong>{review.approved ? 'Approved' : 'Changes requested'}</strong>
                  <p>{review.reviewer} · <time dateTime={review.reviewedAt}>{timeFormat.format(new Date(review.reviewedAt))}</time></p>
                  {review.feedback && <p className="case-description">{review.feedback}</p>}
                </div>}
              </li>
            })}
          </ul>
        </div>
      )}
      {editor && (
        <FormDialog title={proposing ? 'Propose outcome' : 'Add investigation note'} description={reference}
          submitLabel={proposing ? 'Submit for review' : 'Save note'} onClose={() => setEditor(null)}
          onSubmit={async (fields) => {
            await saveInvestigationEntry(reference, editor, String(fields.get('text') ?? ''))
            onSaved(proposing ? 'Proposed outcome submitted for review.' : 'Investigation note saved.')
          }}>
          <div className="field">
            <label htmlFor="investigation-entry">{proposing ? 'Proposed outcome and rationale' : 'Investigation note'}</label>
            <textarea id="investigation-entry" name="text" rows={6} maxLength={4000} required />
          </div>
        </FormDialog>
      )}
    </section>
  )
}
