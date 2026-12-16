import { useState } from 'react'
import { ChevronDown } from 'lucide-react'
import { SignOutDialog } from '../features/auth/SignOutControl'
import { ActionMenu } from '../shared/ActionMenu'

export function ProfileMenu({ name, role, onOpenProfile, onSignedOut }: {
  name: string; role: string; onOpenProfile: () => void; onSignedOut: () => void
}) {
  const [confirming, setConfirming] = useState(false)
  const words = name.trim().split(/\s+/)
  const initials = [words[0], words.length > 1 ? words.at(-1) : undefined].map((word) => word?.[0]).join('').toUpperCase()

  return (
    <div className="sidebar-profile">
      <ActionMenu above label="Profile menu" trigger={<>
        <span className="profile-avatar" aria-hidden="true">{initials}</span>
        <span className="profile-identity"><strong>{name}</strong><span>{role}</span></span>
        <ChevronDown className="profile-chevron" size={16} aria-hidden="true" />
      </>} actions={[
        { label: 'My profile', onSelect: onOpenProfile },
        { label: 'Sign out', danger: true, onSelect: () => setConfirming(true) },
      ]} />
      {confirming && <SignOutDialog onClose={() => setConfirming(false)} onSignedOut={onSignedOut} />}
    </div>
  )
}
