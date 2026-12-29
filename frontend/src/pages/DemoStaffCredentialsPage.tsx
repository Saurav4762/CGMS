import { tabFetch } from '../shared/tabSession'
import { useEffect, useState } from 'react'
import { AccessLayout } from '../widgets/AccessLayout'
import { readJsonResponse } from '../shared/api'

type StaffCredential = { label: string; email: string; password: string }

export function DemoStaffCredentialsPage() {
  const [staff, setStaff] = useState<StaffCredential[] | null>(null)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  useEffect(() => {
    const controller = new AbortController()
    tabFetch('/api/demo/staff-credentials', { cache: 'no-store', signal: controller.signal })
      .then(response => readJsonResponse<StaffCredential[]>(response, 'Demo staff credentials are available on the local demo.'))
      .then(result => { if (!controller.signal.aborted) setStaff(result) })
      .catch((failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load demo staff credentials.')
      })
    return () => controller.abort()
  }, [])

  async function copy(account: StaffCredential, field: 'email' | 'password') {
    setNotice('')
    try {
      await navigator.clipboard.writeText(account[field])
      setNotice(account.label + ' ' + field + ' copied.')
    } catch {
      setNotice('Clipboard access is unavailable. Select the text and copy it manually.')
    }
  }

  return <AccessLayout signIn>
    <h1 id="access-heading">Demo staff credentials</h1>
    <p className="intro">These four roles cover all Gomendra departments in the demo. Passwords change when the demo restarts.</p>
    <p className="access-assistance"><a href="#">Back to sign in</a></p>
    {error && <p className="notice" role="alert">{error}</p>}
    {staff === null && !error && <p role="status">Loading demo staff…</p>}
    <p className="demo-copy-status" role="status">{notice}</p>
    {staff?.map(account => <section className="demo-accounts demo-credential-card" key={account.email}
      aria-label={account.label}>
      <h2>{account.label}</h2>
      <dl className="demo-credential-fields">
        <div><dt>Email</dt><dd><code>{account.email}</code></dd>
          <button type="button" className="secondary-button" onClick={() => void copy(account, 'email')}>Copy email</button></div>
        <div><dt>Password</dt><dd><code>{account.password}</code></dd>
          <button type="button" className="secondary-button" onClick={() => void copy(account, 'password')}>Copy password</button></div>
      </dl>
    </section>)}
  </AccessLayout>
}
