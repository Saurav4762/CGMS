import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { submitGrievance } from '../features/grievances/api'
import type { CaseDetails, FilerWorkspace } from '../features/grievances/api'

type GrievanceSubmissionProps = Pick<FilerWorkspace, 'categoryRoutes' | 'departments' | 'allowsUnassigned'> & {
  endpoint?: string
  onSubmitted: (receipt: CaseDetails) => void
  onCancel: () => void
}

export function GrievanceSubmissionPage({ categoryRoutes, departments, allowsUnassigned, endpoint, onSubmitted, onCancel }: GrievanceSubmissionProps) {
  const heading = useRef<HTMLHeadingElement>(null)
  const [submissionId] = useState(() => crypto.randomUUID())
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [category, setCategory] = useState('')
  const destination = categoryRoutes.find((route) => route.name === category)?.department
  const canSubmit = allowsUnassigned || departments.length > 0

  useEffect(() => { heading.current?.focus() }, [])

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (saving || !canSubmit) return
    const fields = new FormData(event.currentTarget)
    setSaving(true)
    setError('')
    try {
      const receipt = await submitGrievance({
        submissionId,
        subject: String(fields.get('subject') ?? ''),
        description: String(fields.get('description') ?? ''),
        category: String(fields.get('category') ?? '') || null,
        departmentId: String(fields.get('departmentId') ?? '') || null,
      }, endpoint)
      onSubmitted(receipt)
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Couldn’t submit your grievance. Try again.')
    } finally {
      setSaving(false)
    }
  }

  return (
    <>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>Submit a grievance</h1>
          <p>After you submit, use your case reference to track its status in My grievances.</p>
        </div>
      </header>
      <div className="directory-card grievance-form-card">
        {!canSubmit && <p className="notice" role="alert">{endpoint
          ? 'No grievance departments are available. Contact Student Affairs.'
          : 'Ask an administrator to assign a department to your Filer role.'}</p>}
        <form aria-label="Grievance details" onSubmit={handleSubmit}>
          <fieldset className="dialog-fields" disabled={saving || !canSubmit}>
            <div className="field">
              <label htmlFor="grievance-subject">Subject</label>
              <input id="grievance-subject" name="subject" required maxLength={250} />
            </div>
            <div className="grievance-form-fields">
              <div className="field">
                <label htmlFor="grievance-department">
                  Department {allowsUnassigned && <span className="field-hint">(optional)</span>}
                </label>
                {destination ? <input id="grievance-department" value={destination} readOnly /> : (
                <select id="grievance-department" name="departmentId" required={!allowsUnassigned}
                  defaultValue={!allowsUnassigned && departments.length === 1 ? departments[0].id : ''}>
                  <option value="">{allowsUnassigned ? 'Unassigned' : 'Choose a department'}</option>
                  {departments.map((department) => <option key={department.id} value={department.id}>{department.name}</option>)}
                </select>)}
              </div>
              <div className="field">
                <label htmlFor="grievance-category">Category <span className="field-hint">(optional)</span></label>
                <select id="grievance-category" name="category" value={category} onChange={(event) => setCategory(event.target.value)}>
                  <option value="">Let intake choose</option>
                  {categoryRoutes.map(({ name }) => <option key={name} value={name}>{name}</option>)}
                </select>
              </div>
            </div>
            <div className="field">
              <label htmlFor="grievance-description">Description</label>
              <textarea id="grievance-description" name="description" required maxLength={5000} rows={7} />
            </div>
          </fieldset>
          {error && <p className="notice" role="alert">{error}</p>}
          <div className="dialog-actions">
            <button className="secondary-button" type="button" disabled={saving} onClick={onCancel}>Cancel</button>
            <button className="primary-button" type="submit" disabled={saving || !canSubmit}>
              {saving ? 'Submitting…' : 'Submit grievance'}
            </button>
          </div>
        </form>
      </div>
    </>
  )
}
