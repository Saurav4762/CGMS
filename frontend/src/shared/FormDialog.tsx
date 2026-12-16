import { useEffect, useId, useRef, useState } from 'react'
import type { FormEvent, ReactNode } from 'react'

type FormDialogProps = {
  title: string
  description?: string
  submitLabel: string
  busyLabel?: string
  compact?: boolean
  children?: ReactNode
  onClose: () => void
  onSubmit: (fields: FormData) => Promise<void>
}

export function FormDialog({ title, description, submitLabel, busyLabel = 'Saving…', compact,
  children, onClose, onSubmit }: FormDialogProps) {
  const dialog = useRef<HTMLDialogElement>(null)
  const titleId = useId()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    return () => element?.close()
  }, [])

  function closeDialog() {
    dialog.current?.close()
    onClose()
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const fields = new FormData(event.currentTarget)
    setBusy(true)
    setError('')
    try {
      await onSubmit(fields)
      closeDialog()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'The request failed. Try again.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <dialog className={compact ? 'user-dialog compact-dialog' : 'user-dialog'} ref={dialog} aria-labelledby={titleId} onCancel={(event) => {
      event.preventDefault()
      if (!busy) closeDialog()
    }}>
      <header>
        <h2 id={titleId}>{title}</h2>
        {description && <p>{description}</p>}
      </header>
      <form onSubmit={handleSubmit}>
        {children != null && <fieldset disabled={busy} className="dialog-fields">
          {children}
        </fieldset>}
        {error && <p className="notice" role="alert">{error}</p>}
        <div className="dialog-actions">
          <button className="secondary-button" type="button" onClick={closeDialog} disabled={busy}>Cancel</button>
          <button className="primary-button" type="submit" disabled={busy}>{busy ? busyLabel : submitLabel}</button>
        </div>
      </form>
    </dialog>
  )
}
