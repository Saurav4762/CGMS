import { useEffect, useState } from 'react'
import { getCase } from './api'
import type { CaseDetails } from './api'

const timeFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

export function GrievanceCaseDetails({ reference }: { reference: string }) {
  const [details, setDetails] = useState<CaseDetails | null>(null)
  const [error, setError] = useState('')
  const [copyNotice, setCopyNotice] = useState('')

  useEffect(() => {
    const controller = new AbortController()
    getCase(reference, controller.signal).then(
      (value) => { if (!controller.signal.aborted) setDetails(value) },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setError(failure instanceof Error ? failure.message : 'Couldn’t load this case.')
        }
      },
    )
    return () => controller.abort()
  }, [reference])

  async function copyReference() {
    try {
      await navigator.clipboard.writeText(reference)
      setCopyNotice('Case reference copied.')
    } catch {
      setCopyNotice('Select the case reference to copy it.')
    }
  }

  return (
    <section className="directory-card grievance-detail" aria-labelledby="grievance-case-title">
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
          <div className="grievance-detail-section">
            <div className="case-reference-line">
              <span className="case-reference">{details.reference}</span>
              <button className="secondary-button" type="button" onClick={copyReference}>Copy case reference</button>
            </div>
            <div role="status">{copyNotice && <p className="field-hint">{copyNotice}</p>}</div>
            <h2 id="grievance-case-title">{details.subject}</h2>
            <dl className="case-metadata">
              <div><dt>Status</dt><dd><span className="user-status active">{details.status}</span></dd></div>
              <div><dt>Submitted</dt><dd><time dateTime={details.submittedAt}>{timeFormat.format(new Date(details.submittedAt))}</time></dd></div>
              {details.category && <div><dt>Category</dt><dd>{details.category}</dd></div>}
              {details.closedAt && <div><dt>Closed</dt><dd><time dateTime={details.closedAt}>{timeFormat.format(new Date(details.closedAt))}</time></dd></div>}
            </dl>
          </div>
          <div className="grievance-detail-section">
            <h3>Description</h3>
            <p className="case-description">{details.description}</p>
          </div>
          {details.outcome && <div className="grievance-detail-section">
            <h3>Outcome</h3>
            <p className="case-description">{details.outcome.message}</p>
            <p className="field-hint">Shared <time dateTime={details.outcome.sharedAt}>{timeFormat.format(new Date(details.outcome.sharedAt))}</time></p>
          </div>}
        </>
      )}
    </section>
  )
}
