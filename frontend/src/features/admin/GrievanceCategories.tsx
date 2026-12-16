import { useEffect, useRef, useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { createGrievanceCategory, getGrievanceCategories, updateGrievanceCategory } from './api'
import type { ManagedGrievanceCategory } from './api'

export function GrievanceCategories() {
  const heading = useRef<HTMLHeadingElement>(null)
  const [categories, setCategories] = useState<ManagedGrievanceCategory[] | null>(null)
  const [editor, setEditor] = useState<ManagedGrievanceCategory | 'create' | null>(null)
  const [attempt, setAttempt] = useState(0)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  useEffect(() => { heading.current?.focus() }, [])
  useEffect(() => {
    const controller = new AbortController()
    getGrievanceCategories(controller.signal).then(
      (result) => { if (!controller.signal.aborted) setCategories(result) },
      (failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load grievance categories.')
      },
    )
    return () => controller.abort()
  }, [attempt])

  function refresh() {
    setCategories(null)
    setError('')
    setNotice('')
    setAttempt((current) => current + 1)
  }

  return (
    <>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>Grievance categories</h1>
          <p>Active categories appear in the intake queue. Existing cases keep their saved labels.</p>
        </div>
        <div className="directory-actions">
          <button type="button" className="secondary-button" onClick={refresh} disabled={!categories && !error}>Refresh</button>
          <button type="button" className="primary-button" onClick={() => setEditor('create')} disabled={!categories}>Create category</button>
        </div>
      </header>
      <div role="status">{notice && <p className="directory-success">{notice}</p>}</div>
      <section className="directory-card" aria-label="Grievance category list">
        {error ? <p className="directory-state" role="alert">{error}</p> : !categories ? (
          <p className="directory-state" role="status">Loading categories…</p>
        ) : categories.length === 0 ? <p className="directory-state">Create a category to make it available to intake officers.</p> : (
          <div className="directory-table-wrap" role="region" aria-label="Grievance categories table" tabIndex={0}>
            <table className="directory-table department-table">
              <thead><tr><th scope="col">Category</th><th scope="col">Status</th><th scope="col">Actions</th></tr></thead>
              <tbody>
                {categories.map((category) => <tr key={category.id}>
                  <th scope="row">{category.name}</th>
                  <td><span className={category.isActive ? 'user-status active' : 'user-status'}>{category.isActive ? 'Active' : 'Archived'}</span></td>
                  <td><button type="button" className="secondary-button" aria-label={`Edit category ${category.name}`}
                    onClick={() => setEditor(category)}>Edit</button></td>
                </tr>)}
              </tbody>
            </table>
          </div>
        )}
      </section>
      {editor && <FormDialog title={editor === 'create' ? 'Create grievance category' : 'Edit grievance category'}
        submitLabel={editor === 'create' ? 'Create category' : 'Save category'} onClose={() => setEditor(null)}
        onSubmit={async (fields) => {
          const name = String(fields.get('name') ?? '')
          const saved = editor === 'create' ? await createGrievanceCategory(name)
            : await updateGrievanceCategory(editor.id, name, fields.get('status') === 'active')
          setCategories((current) => [...(current ?? []).filter((category) => category.id !== saved.id), saved]
            .sort((first, second) => first.name.localeCompare(second.name)))
          setNotice(editor === 'create' ? `Created ${saved.name}.` : `Saved ${saved.name}.`)
        }}>
        <div className="field">
          <label htmlFor="grievance-category-name">Category name</label>
          <input id="grievance-category-name" name="name" maxLength={100} required defaultValue={editor === 'create' ? '' : editor.name} />
        </div>
        {editor !== 'create' && <div className="field">
          <label htmlFor="grievance-category-status">Status</label>
          <select id="grievance-category-status" name="status" defaultValue={editor.isActive ? 'active' : 'archived'}>
            <option value="active">Active</option>
            <option value="archived">Archived</option>
          </select>
        </div>}
      </FormDialog>}
    </>
  )
}
