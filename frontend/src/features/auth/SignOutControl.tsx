import { useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { signOut } from './api'

export function SignOutControl({ onSignedOut }: { onSignedOut: () => void }) {
  const [confirming, setConfirming] = useState(false)

  return (
    <>
      <button className="secondary-button" type="button" aria-haspopup="dialog" aria-expanded={confirming}
        onClick={() => setConfirming(true)}>Sign out</button>
      {confirming && <FormDialog compact title="Are you sure you want to exit?" submitLabel="Sign out"
        busyLabel="Signing out…" onClose={() => setConfirming(false)} onSubmit={async () => {
          await signOut()
          onSignedOut()
        }} />}
    </>
  )
}
