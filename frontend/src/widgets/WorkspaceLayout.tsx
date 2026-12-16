import { useContext, useState } from 'react'
import type { ReactNode } from 'react'
import { signOut } from '../features/auth/api'
import { WorkspaceNavigationContext } from './WorkspaceNavigationContext'
import './workspace.css'

type WorkspaceLayoutProps = {
  children: ReactNode
  name: string
  role: string
  navigation: ReactNode
  onSignedOut: () => void
}

export function WorkspaceLayout({ children, name, role, navigation, onSignedOut }: WorkspaceLayoutProps) {
  const extraNavigation = useContext(WorkspaceNavigationContext)
  const [signingOut, setSigningOut] = useState(false)
  const [error, setError] = useState('')

  async function handleSignOut() {
    setSigningOut(true)
    setError('')
    try {
      await signOut()
      onSignedOut()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Sign-out failed. Try again.')
    } finally {
      setSigningOut(false)
    }
  }

  return (
    <div className="admin-shell">
      <header className="admin-sidebar">
        <a className="admin-brand" href="/" aria-label="CGMS home">
          <span className="wordmark-icon" aria-hidden="true"><i /><i /><i /></span>
          <span>CGMS</span>
        </a>
        <nav aria-label="Workspace">{navigation}{extraNavigation}</nav>
      </header>
      <div className="admin-workspace">
        <div className="admin-topbar">
          <div className="admin-identity"><strong>{name}</strong><span>{role}</span></div>
          <button className="secondary-button" type="button" onClick={handleSignOut} disabled={signingOut}>
            {signingOut ? 'Signing out…' : 'Sign out'}
          </button>
        </div>
        <main className="admin-main">
          {error && <p className="notice" role="alert">{error}</p>}
          {children}
        </main>
      </div>
    </div>
  )
}
