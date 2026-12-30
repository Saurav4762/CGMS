import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import type { Account } from '../features/auth/api'
import { readJsonResponse, writeWithCsrf } from '../shared/api'
import { WorkspaceLayout } from '../widgets/WorkspaceLayout'
import { WorkspaceNavButton } from '../widgets/WorkspaceNavButton'
import { tabFetch } from '../shared/tabSession'

type Organization = { slug: string; name: string; ready: boolean }

export function SuperAdminPage({ account, onSignedOut }: { account: Account; onSignedOut: () => void }) {
  const [email, setEmail] = useState('')
  const [organizations, setOrganizations] = useState<Organization[]>([])
  const [revision, setRevision] = useState(0)
  const [selected, setSelected] = useState('')
  const [name, setName] = useState('')
  const [slug, setSlug] = useState('')
  const [directoryError, setDirectoryError] = useState('')
  const [notice, setNotice] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    const controller = new AbortController()
    tabFetch('/api/super-admin/organizations', { cache: 'no-store', signal: controller.signal })
      .then(response => readJsonResponse<Organization[]>(response, 'Could not load organizations.'))
      .then(items => {
        if (!controller.signal.aborted) {
          setOrganizations(items)
          setDirectoryError('')
        }
      })
      .catch((failure: unknown) => {
        if (!controller.signal.aborted) setDirectoryError(failure instanceof Error ? failure.message : 'Could not load organizations.')
      })
    return () => controller.abort()
  }, [revision])

  async function create(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError('')
    setNotice('')
    try {
      const response = await writeWithCsrf('/api/super-admin/organizations', { slug, name })
      const organization = await readJsonResponse<Organization>(response, 'Could not create the organization.')
      setOrganizations(items => [...items.filter(item => item.slug !== organization.slug), organization]
        .sort((a, b) => a.name.localeCompare(b.name)))
      setSelected(organization.slug)
      setName('')
      setSlug('')
      setNotice(organization.name + ' is ready. You can now invite its administrator.')
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Could not create the organization.')
      setRevision(value => value + 1)
    } finally {
      setBusy(false)
    }
  }

  async function invite(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError('')
    setNotice('')
    try {
      const path = selected ? '/api/super-admin/organizations/' + selected + '/administrator-invitation'
        : '/api/super-admin/administrator-invitation'
      const response = await writeWithCsrf(path, { email })
      const result = await readJsonResponse<{ email: string }>(response, 'Couldn’t send the invitation.')
      setNotice(`Invitation sent to ${result.email}. The link expires in 24 hours.`)
      setEmail('')
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Couldn’t send the invitation.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <WorkspaceLayout name={account.displayName} role="Super Admin" onSignedOut={onSignedOut}
      auditEndpoint="/api/super-admin/audit-log" navigation={
        <WorkspaceNavButton aria-current="page">Organizations</WorkspaceNavButton>
      }>
      <section className="directory-card grievance-detail-section">
      <h1>Organizations</h1>
      {notice && <p className="intro" role="status">{notice}</p>}
      {error && <p className="notice" role="alert">{error}</p>}
      {directoryError && <p className="notice" role="alert">{directoryError}</p>}
      {directoryError && <button type="button" className="secondary-button" onClick={() => setRevision(value => value + 1)}>Refresh organizations</button>}
      <ul>
        <li><a href="/">Gomendra Multiple College</a></li>
        {organizations.map(item => (
          <li key={item.slug}>{item.ready ? <a href={'/org/' + item.slug + '/'}>{item.name}</a>
            : <button className="secondary-button" type="button" disabled={busy} onClick={() => {
              setName(item.name)
              setSlug(item.slug)
            }}>Retry setup for {item.name}</button>}</li>
        ))}
      </ul>
      <h2>Create organization</h2>
      <form className="sign-in-form" onSubmit={create}>
        <div className="field">
          <label htmlFor="organization-name">Organization name</label>
          <input id="organization-name" value={name} onChange={event => setName(event.target.value)}
            maxLength={200} required readOnly={busy} />
        </div>
        <div className="field">
          <label htmlFor="organization-slug">URL slug</label>
          <input id="organization-slug" value={slug} onChange={event => setSlug(event.target.value)}
            pattern="[a-z0-9]+(?:-[a-z0-9]+)*" minLength={2} maxLength={48} placeholder="example-college"
            required readOnly={busy} />
        </div>
        <button className="primary-button" disabled={busy}>Create organization</button>
      </form>
      <h2>Invite an administrator</h2>
      <p className="intro">Accepting the invitation transfers administrator access for the selected organization.</p>
      <form className="sign-in-form" onSubmit={invite}>
        <div className="field">
          <label htmlFor="administrator-organization">Organization</label>
          <select id="administrator-organization" value={selected} disabled={busy}
            onChange={event => setSelected(event.target.value)}>
            <option value="">Gomendra Multiple College</option>
            {organizations.filter(item => item.ready).map(item => <option key={item.slug} value={item.slug}>{item.name}</option>)}
          </select>
        </div>
        <div className="field">
          <label htmlFor="administrator-email">Administrator email</label>
          <input id="administrator-email" type="email" autoComplete="off" value={email}
            onChange={event => setEmail(event.target.value)} maxLength={254} required readOnly={busy} />
        </div>
        <button className="primary-button" disabled={busy}>{busy ? 'Sending…' : 'Send invitation'}</button>
      </form>
      </section>
    </WorkspaceLayout>
  )
}
