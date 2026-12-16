import { useContext } from 'react'
import type { ReactNode } from 'react'
import { SignOutControl } from '../features/auth/SignOutControl'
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

  return (
    <div className="admin-shell">
      <header className="admin-sidebar">
        <a className="admin-brand" href="/" aria-label="CGMS home">
          <span className="brand-mark" aria-hidden="true">C</span>
          <span>CGMS</span>
        </a>
        <nav aria-label="Workspace">{navigation}{extraNavigation}</nav>
      </header>
      <div className="admin-workspace">
        <div className="admin-topbar">
          <div className="admin-identity"><strong>{name}</strong><span>{role}</span></div>
          <SignOutControl onSignedOut={onSignedOut} />
        </div>
        <main className="admin-main">
          {children}
        </main>
      </div>
    </div>
  )
}
