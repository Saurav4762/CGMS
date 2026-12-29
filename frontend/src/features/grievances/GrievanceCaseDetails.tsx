import { useEffect, useState } from 'react'
import { getCase } from './api'
import type { CaseDetails, CaseStatus } from './api'
import { GrievanceCaseHeader, GrievanceNextAction } from './GrievanceCaseHeader'

const timeFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

const studentNextAction: Record<CaseStatus, string> = {
  Submitted: 'Intake staff will acknowledge your case.',
  Acknowledged: 'Intake staff will assign your case to an officer.',
  'Under review': 'Staff are working on your case. Check back here for the outcome.',
  Resolved: 'The reviewer will share the approved outcome here.',
  Closed: 'Your case is complete.',
  Cancelled: 'Intake staff cancelled this grievance.',
}

export function GrievanceCaseDetails({ reference, endpoint }: { reference: string; endpoint?: string }) {
  const [details, setDetails] = useState<CaseDetails | null>(null)
  const [error, setError] = useState('')
  const [copyNotice, setCopyNotice] = useState('')

  useEffect(() => {
    const controller = new AbortController()
    getCase(reference, controller.signal, endpoint).then(
      (value) => { if (!controller.signal.aborted) setDetails(value) },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setError(failure instanceof Error ? failure.message : 'Couldn’t load this case.')
        }
      },
    )
    return () => controller.abort()
  }, [reference, endpoint])

  async function copyReference() {
    try {
      await navigator.clipboard.writeText(reference)
      setCopyNotice('Case reference copied.')
    } catch {
      setCopyNotice('Select the case reference to copy it.')
    }
  }

  return (
    <section id="selected-grievance" tabIndex={-1} className="directory-card grievance-detail" aria-labelledby="grievance-case-title">
      {error ? (
        <div className="grievance-detail-section">
          <h2 id="grievance-case-title">Case details</h2>
          <p className="notice" role="alert">{error}</p>
        </div>
      ) : !details ? (
        <div className="grievance-detail-section">
          <h2 id="grievance-case-title">Case details</h2>
          <p role="status">Loading case details…</p>
        </div>
      ) : (
        <>
          <GrievanceCaseHeader headingId="grievance-case-title" subject={details.subject} reference={details.reference} status={details.status}>
            <button className="secondary-button" type="button" onClick={copyReference}>Copy case reference</button>
          </GrievanceCaseHeader>
          {copyNotice && <p className="field-hint grievance-copy-notice" role="status">{copyNotice}</p>}
          <GrievanceNextAction hint={details.outcome ? 'Read the shared outcome below.' : studentNextAction[details.status]} />
          {details.outcome && <div className="grievance-detail-section grievance-outcome">
            <h3>Shared outcome</h3>
            <p className="case-description">{details.outcome.message}</p>
            <p className="field-hint">Shared <time dateTime={details.outcome.sharedAt}>{timeFormat.format(new Date(details.outcome.sharedAt))}</time></p>
          </div>}
          {details.cancellationReason && <div className="grievance-detail-section">
            <h3>Cancellation reason</h3>
            <p className="case-description">{details.cancellationReason}</p>
          </div>}
          <div className="grievance-detail-section">
            <dl className="case-metadata">
              <div><dt>Submitted</dt><dd><time dateTime={details.submittedAt}>{timeFormat.format(new Date(details.submittedAt))}</time></dd></div>
              {details.category && <div><dt>Category</dt><dd>{details.category}</dd></div>}
              {details.closedAt && <div><dt>Closed</dt><dd><time dateTime={details.closedAt}>{timeFormat.format(new Date(details.closedAt))}</time></dd></div>}
            </dl>
          </div>
          <div className="grievance-detail-section">
            <h3>Description</h3>
            <p className="case-description">{details.description}</p>
          </div>
        </>
      )}
    </section>
  )
}
