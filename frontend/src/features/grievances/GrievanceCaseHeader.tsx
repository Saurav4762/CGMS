import type { ReactNode } from 'react'

export function GrievanceStatusBadge({ status }: { status: string }) {
  const variant = status === 'Closed' || status === 'Cancelled' ? 'closed' : status === 'Resolved' ? 'resolved' : 'open'
  return <span className={`grievance-status grievance-status-${variant}`}>{status === 'AwaitingReview' ? 'Awaiting review' : status}</span>
}

export function GrievanceCaseJump() {
  return (
    <a className="case-jump" href="#selected-grievance" onClick={(event) => {
      const detail = document.getElementById('selected-grievance')
      if (!detail) return
      event.preventDefault()
      detail.focus({ preventScroll: true })
      detail.scrollIntoView({ block: 'start' })
    }}>Go to selected case</a>
  )
}

export function GrievanceCaseHeader({ headingId, subject, reference, status, children }: {
  headingId: string
  subject: string
  reference: string
  status: string
  children?: ReactNode
}) {
  return (
    <header className="grievance-detail-section grievance-case-header">
      <div className="grievance-case-heading">
        <h2 id={headingId}>{subject}</h2>
        <span className="grievance-case-status"><span className="sr-only">Case status: </span><GrievanceStatusBadge status={status} /></span>
      </div>
      <div className="case-reference-line">
        <span className="case-reference">{reference}</span>
        {children}
      </div>
    </header>
  )
}

export function GrievanceNextAction({ hint, children }: { hint: string; children?: ReactNode }) {
  return (
    <div className="grievance-detail-section grievance-next-action">
      <div><h3>Next action</h3><p>{hint}</p></div>
      {children && <div className="directory-actions grievance-actions">{children}</div>}
    </div>
  )
}
