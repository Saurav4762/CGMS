import { useEffect, useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { acknowledgeCase, assignCase, cancelGrievance, categorizeCase, getIntakeCase } from './intakeApi'
import type { IntakeDetails, IntakeQueue } from './intakeApi'
import { GrievanceCaseHeader, GrievanceNextAction } from './GrievanceCaseHeader'
import { GrievanceTargetDate } from './GrievanceTargetDate'
import { CaseAuditHistory } from './CaseAuditHistory'

type IntakeCasePanelProps = Pick<IntakeQueue, 'departments' | 'categories' | 'allowsUnassigned'> & {
  reference: string
  onChanged: (message: string) => void
  onCancelled: (reference: string) => void
}

const submittedDate = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

export function IntakeCasePanel({ reference, departments, categories, allowsUnassigned, onChanged, onCancelled }: IntakeCasePanelProps) {
  const [details, setDetails] = useState<IntakeDetails | null>(null)
  const [error, setError] = useState('')
  const [acknowledging, setAcknowledging] = useState(false)
  const [destination, setDestination] = useState('')
  const [editor, setEditor] = useState<'category' | 'assign' | 'cancel' | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    getIntakeCase(reference, controller.signal).then(
      (result) => { if (!controller.signal.aborted) setDetails(result) },
      (failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load this case.')
      },
    )
    return () => controller.abort()
  }, [reference])

  async function acknowledge() {
    setError('')
    setAcknowledging(true)
    try {
      await acknowledgeCase(reference)
      onChanged(`Acknowledged ${reference}.`)
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Couldn’t acknowledge this case.')
    } finally {
      setAcknowledging(false)
    }
  }

  if (!details) {
    return (
      <section id="selected-grievance" tabIndex={-1} className="directory-card grievance-detail" aria-labelledby="intake-case-title">
        <div className="grievance-detail-section">
          <h2 id="intake-case-title">Case details</h2>
          {error ? <p className="notice" role="alert">{error}</p> : <p role="status">Loading case details…</p>}
        </div>
      </section>
    )
  }

  const item = details.case
  const department = departments.find((entry) => entry.id === item.departmentId)
  const activeCategory = categories.find((entry) => entry.name === item.category)
  const reassign = !!details.assignmentId
  const action = reassign ? 'Reassign officer' : 'Assign officer'
  const submitted = item.status === 'Submitted'
  const needsReview = activeCategory && !details.categoryReviewed
  const categorizeNext = !submitted && (!activeCategory || needsReview) && categories.length > 0
  const nextAction = reassign ? 'Choose another eligible officer. Investigation history will be kept.' : submitted ? 'Acknowledge receipt of this grievance.'
    : needsReview ? 'Confirm the submitted category or choose a different one.'
    : categorizeNext ? 'Choose a category and check the department before assigning an officer.'
      : details.officers.length ? 'Assign a case officer to investigate.'
        : 'Choose a department with an eligible case officer, or ask an administrator to grant the role.'
  return (
    <section id="selected-grievance" tabIndex={-1} className="directory-card grievance-detail" aria-labelledby="intake-case-title">
      <GrievanceCaseHeader headingId="intake-case-title" subject={item.subject} reference={item.reference} status={item.status} />
      {details.canCancel && <GrievanceNextAction hint={nextAction}>
        {submitted && <button className="primary-button" type="button" onClick={acknowledge} disabled={acknowledging}>
          {acknowledging ? 'Acknowledging…' : 'Acknowledge'}
        </button>}
        <button className={categorizeNext ? 'primary-button' : 'secondary-button'} type="button"
          onClick={() => {
            setDestination(item.departmentId ?? '')
            setEditor('category')
          }} disabled={reassign || acknowledging || categories.length === 0}>
          {needsReview ? 'Review category' : item.category ? 'Change category or department' : 'Categorize'}
        </button>
        {!submitted && <button className={categorizeNext ? 'secondary-button' : 'primary-button'} type="button"
          onClick={() => setEditor('assign')} disabled={(!reassign && !details.categoryReviewed) || details.officers.length === 0}>{action}</button>}
        <button className="secondary-button" type="button" disabled={acknowledging}
          onClick={() => setEditor('cancel')}>Cancel grievance</button>
      </GrievanceNextAction>}
      {error && <p className="notice grievance-action-notice" role="alert">{error}</p>}
      {details.canCancel && categories.length === 0 && <p className="field-hint grievance-action-notice">Ask a System Administrator to add an active grievance category.</p>}
      <div className="grievance-detail-section">
        <dl className="case-metadata">
          <div><dt>Category</dt><dd>{item.category ?? 'Uncategorized'}{activeCategory && (details.categoryReviewed ? ' (reviewed)' : ' (submitted)')}</dd></div>
          <div><dt>Department</dt><dd>{department?.name ?? 'Unassigned'}</dd></div>
          <div><dt>Submitted</dt><dd><time dateTime={item.submittedAt}>{submittedDate.format(new Date(item.submittedAt))}</time></dd></div>
          <GrievanceTargetDate label="Acknowledgment target" dueAt={details.targets.acknowledgmentDueAt} />
          <GrievanceTargetDate label="Resolution target" dueAt={details.targets.resolutionDueAt} />
        </dl>
      </div>
      <div className="grievance-detail-section">
        <h3>Description</h3>
        <p className="case-description">{details.description}</p>
      </div>
      {details.cancellationReason && <div className="grievance-detail-section">
        <h3>Cancellation reason</h3>
        <p className="case-description">{details.cancellationReason}</p>
      </div>}
      <CaseAuditHistory endpoint="/api/grievance-intake" reference={item.reference} />
      {editor === 'cancel' && <FormDialog title="Cancel grievance" submitLabel="Confirm cancellation" description={item.reference}
        onClose={() => setEditor(null)} onSubmit={async (fields) => {
          await cancelGrievance(item.reference, String(fields.get('reason') ?? '').trim())
          onCancelled(item.reference)
        }}>
        <div className="field">
          <label htmlFor="intake-cancellation-reason">Cancellation reason</label>
          <textarea id="intake-cancellation-reason" name="reason" rows={4} maxLength={2000} required />
          <p className="field-hint">The filer can read this reason. Cancelling ends work on the grievance.</p>
        </div>
      </FormDialog>}
      {editor === 'category' && (
        <FormDialog title="Category and department" submitLabel={needsReview ? "Confirm category" : "Save category"} description={item.reference}
          onClose={() => setEditor(null)} onSubmit={async (fields) => {
            const category = String(fields.get('category') ?? '')
            const departmentId = String(fields.get('department') ?? '') || null
            if (details.categoryReviewed && category === item.category && departmentId === item.departmentId) return
            await categorizeCase(item, category, departmentId)
            onChanged(`Saved the category for ${item.reference}.`)
          }}>
          <div className="field">
            <label htmlFor="intake-category">Category</label>
            <select id="intake-category" name="category" defaultValue={activeCategory?.name ?? ''} required
              onChange={(event) => {
                const route = categories.find((entry) => entry.name === event.target.value)?.departmentId
                setDestination(route && departments.some((unit) => unit.id === route) ? route : item.departmentId ?? '')
              }}>
              <option value="">Choose an active category</option>
              {categories.map((entry) => <option key={entry.id} value={entry.name}>{entry.name}</option>)}
            </select>
            {item.category && !activeCategory && <p className="field-hint">Current label is {item.category}. Select an active category to update it.</p>}
          </div>
          <div className="field">
            <label htmlFor="intake-department">Department</label>
            <select id="intake-department" name="department" value={destination} onChange={(event) => setDestination(event.target.value)} required={!allowsUnassigned}>
              {allowsUnassigned && <option value="">Unassigned</option>}
              {departments.map((entry) => <option key={entry.id} value={entry.id}>{entry.name}</option>)}
            </select>
          </div>
        </FormDialog>
      )}
      {editor === 'assign' && (
        <FormDialog title={action} submitLabel={action} description={item.reference}
          onClose={() => setEditor(null)} onSubmit={async (fields) => {
            const result = await assignCase(item, String(fields.get('officer') ?? ''), details.assignmentId)
            onChanged(`Assigned ${item.reference} to ${result.officerName}.`)
          }}>
          <div className="field">
            <label htmlFor="intake-officer">Case officer</label>
            <select id="intake-officer" name="officer" required>
              <option value="">Choose a case officer</option>
              {details.officers.map((officer) =>
                <option key={officer.id} value={officer.id}>{officer.displayName} · {officer.email}</option>)}
            </select>
          </div>
        </FormDialog>
      )}
    </section>
  )
}
