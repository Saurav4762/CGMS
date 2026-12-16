import { useEffect, useRef, useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { createGrievanceCategory, getGrievanceCategories, updateGrievanceCategory } from './api'
import type { ManagedGrievanceCategory } from './api'
import './workflow-settings.css'

function CategoryList({ id, title, categories, emptyMessage, onEdit }: {
  id: string; title: string; categories: ManagedGrievanceCategory[]; emptyMessage: string;
  onEdit: (category: ManagedGrievanceCategory) => void
}) {
  return (
    <section className="directory-card workflow-card" aria-labelledby={id}>
      <div className="directory-tools"><h2 id={id}>{title}</h2></div>
      {categories.length === 0 ? <p className="directory-state">{emptyMessage}</p> : (
        <ul className="workflow-records" role="list">
          {categories.map((category) => <li className="workflow-record" key={category.id}>
            <h3>{category.name}</h3>
            <button type="button" className="secondary-button" aria-label={`Edit category ${category.name}`}
              onClick={() => onEdit(category)}>Edit</button>
          </li>)}
        </ul>
      )}
    </section>
  )
}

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
      {error ? <p className="notice" role="alert">{error}</p> : !categories ? (
        <p className="directory-state" role="status">Loading categories…</p>
      ) : (
        <div className="workflow-settings-grid">
          <CategoryList id="active-categories" title="Active categories" categories={categories.filter((category) => category.isActive)}
            emptyMessage="Create a category to make it available to intake officers." onEdit={setEditor} />
          <CategoryList id="archived-categories" title="Archived categories" categories={categories.filter((category) => !category.isActive)}
            emptyMessage="No archived categories." onEdit={setEditor} />
        </div>
      )}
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
          <select id="grievance-category-status" name="status" defaultValue={editor.isActive ? 'active' : 'archived'}
            aria-describedby="grievance-category-status-hint">
            <option value="active">Active</option>
            <option value="archived">Archived</option>
          </select>
          <p className="field-hint" id="grievance-category-status-hint">Intake officers can select active categories. Existing cases keep their saved labels.</p>
        </div>}
      </FormDialog>}
    </>
  )
}
