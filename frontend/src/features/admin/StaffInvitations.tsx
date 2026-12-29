import { useEffect, useState } from 'react'
import { cancelStaffInvitation, getStaffInvitations, inviteStaff, roleLabel } from './api'
import type { StaffInvitation } from './api'

const date = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

export function StaffInvitations({ revision, refresh }: { revision: number; refresh: () => void }) {
  const [invitations, setInvitations] = useState<StaffInvitation[] | null>(null)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [busy, setBusy] = useState('')

  useEffect(() => {
    const controller = new AbortController()
    getStaffInvitations(controller.signal).then(
      (data) => { if (!controller.signal.aborted) setInvitations(data) },
      (failure: unknown) => { if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load invitations.') },
    )
    return () => controller.abort()
  }, [revision])

  async function update(item: StaffInvitation, action: 'resend' | 'cancel') {
    setBusy(item.id)
    setError('')
    setNotice('')
    try {
      if (action === 'resend') await inviteStaff(item.email, item.departmentId, item.roleId)
      else await cancelStaffInvitation(item.id)
      setNotice(action === 'resend' ? 'Invitation sent.' : 'Invitation cancelled.')
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Couldn’t update the invitation.')
    } finally {
      setBusy('')
      refresh()
    }
  }

  return (
    <section className="directory-card staff-invitations" aria-labelledby="staff-invitations-heading">
      <div className="directory-tools"><div>
        <h2 id="staff-invitations-heading">Staff invitations</h2>
        <p>Invited departments and roles take effect when staff accept.</p>
      </div></div>
      {error && <p className="notice staff-invitation-message" role="alert">{error}</p>}
      {notice && <p className="directory-success staff-invitation-message" role="status">{notice}</p>}
      {!invitations ? !error && <p className="directory-state" role="status">Loading invitations…</p>
        : invitations.length === 0 ? <p className="directory-state">No staff invitations yet.</p> : (
          <ul className="staff-invitation-list" role="list">
            {invitations.map((item) => (
              <li key={item.id}>
                <div>
                  <strong>{item.email}</strong>
                  <div className="directory-email">Invited department: {item.departmentName ?? 'Unassigned'}</div>
                  <div className="directory-email">Invited role: {item.roleName ? roleLabel(item.roleName) : 'Assign later'}</div>
                  {item.status === 'Pending' && (
                    <div className="directory-email">Link expires <time dateTime={item.expiresAt}>{date.format(new Date(item.expiresAt))}</time></div>
                  )}
                </div>
                <span className={item.status === 'Accepted' ? 'user-status active' : 'user-status'}>{item.status}</span>
                {item.status !== 'Accepted' && <div className="directory-actions">
                  <button className="secondary-button" type="button" disabled={Boolean(busy)}
                    onClick={() => { void update(item, 'resend') }}>Resend</button>
                  {item.status === 'Pending' && <button className="secondary-button" type="button" disabled={Boolean(busy)}
                    onClick={() => { void update(item, 'cancel') }}>Cancel invitation</button>}
                </div>}
              </li>
            ))}
          </ul>
        )}
    </section>
  )
}
