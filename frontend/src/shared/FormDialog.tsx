import { useEffect, useRef, useState } from 'react'
import type { FormEvent, ReactNode } from 'react'

type FormDialogProps = {
  title: string
  description?: string
  submitLabel: string
  children: ReactNode
  onClose: () => void
  onSubmit: (fields: FormData) => Promise<void>
}

export function FormDialog({ title, description, submitLabel, children, onClose, onSubmit }: FormDialogProps) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    return () => element?.close()
  }, [])

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const fields = new FormData(event.currentTarget)
    setBusy(true)
    setError('')
    try {
      await onSubmit(fields)
      onClose()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'The request failed. Try again.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <dialog className="user-dialog" ref={dialog} aria-labelledby="form-dialog-title" onCancel={(event) => {
      event.preventDefault()
      if (!busy) onClose()
    }}>
      <header>
        <h2 id="form-dialog-title">{title}</h2>
        {description && <p>{description}</p>}
      </header>
      <form onSubmit={handleSubmit}>
        <fieldset disabled={busy} className="dialog-fields">
          {children}
        </fieldset>
        {error && <p className="notice" role="alert">{error}</p>}
        <div className="dialog-actions">
          <button className="secondary-button" type="button" onClick={onClose} disabled={busy}>Cancel</button>
          <button className="primary-button" type="submit" disabled={busy}>{busy ? 'Saving…' : submitLabel}</button>
        </div>
      </form>
    </dialog>
  )
}
