import { useContext, useEffect, useRef, useState, useSyncExternalStore } from 'react'
import type { ReactNode } from 'react'
import { Menu, PanelLeftClose, PanelLeftOpen, X } from 'lucide-react'
import { roleLabel } from '../features/admin/api'
import { AccountPage } from '../pages/AccountPage'
import { ProfileMenu } from './ProfileMenu'
import { BrandMark } from './BrandMark'
import { WorkspaceAccountContext, WorkspaceNavigationContext } from './WorkspaceNavigationContext'
import { readTabSelection, rememberTabSelection } from '../shared/tabNavigation'
import './workspace.css'

type WorkspaceLayoutProps = {
  children: ReactNode
  name: string
  role: string
  navigation: ReactNode
  onSignedOut: () => void
}

const compactViewport = '(width < 1024px)'
const profileSelections = ['workspace', 'profile'] as const

function subscribeViewport(callback: () => void) {
  const query = window.matchMedia(compactViewport)
  query.addEventListener('change', callback)
  return () => query.removeEventListener('change', callback)
}

export function WorkspaceLayout({ children, name, role, navigation, onSignedOut }: WorkspaceLayoutProps) {
  const extraNavigation = useContext(WorkspaceNavigationContext)
  const account = useContext(WorkspaceAccountContext)
  const roles = account?.roles.map((grant) => roleLabel(grant.role))
  const displayRole = roles?.find((label) => label === role) ?? roles?.[0] ?? role
  const [showProfile, setShowProfile] = useState(() => account != null &&
    readTabSelection(account.navigationSessionId, 'profile', profileSelections, 'workspace') === 'profile')
  const compact = useSyncExternalStore(subscribeViewport, () => window.matchMedia(compactViewport).matches)
  const [collapsed, setCollapsed] = useState(false)
  const [open, setOpen] = useState(false)
  const drawerOpen = compact && open
  const drawerClose = useRef<HTMLButtonElement>(null)
  const menuButton = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    if (drawerOpen) drawerClose.current?.focus()
  }, [drawerOpen])

  function closeDrawer() {
    setOpen(false)
    requestAnimationFrame(() => menuButton.current?.focus())
  }

  function changeProfile(visible: boolean) {
    if (account) rememberTabSelection(account.navigationSessionId, 'profile', visible ? 'profile' : 'workspace')
    setShowProfile(visible)
  }

  return (
    <div className="admin-shell" data-collapsed={!compact && collapsed} data-drawer-open={drawerOpen}>
      <aside className="admin-sidebar" id="workspace-sidebar" inert={compact && !drawerOpen}
        onKeyDown={(event) => {
          if (drawerOpen && event.key === 'Escape' && !event.defaultPrevented &&
            !(event.target instanceof Element && event.target.closest('dialog'))) closeDrawer()
        }}>
        <div className="admin-sidebar-header">
          <a className="admin-brand" href="/" aria-label="CGMS home"><BrandMark /><span>CGMS</span></a>
          {compact ? <button ref={drawerClose} type="button" className="sidebar-toggle" aria-label="Close navigation"
            onClick={closeDrawer}><X size={20} aria-hidden="true" /></button>
            : <button type="button" className="sidebar-toggle" aria-label={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
              aria-expanded={!collapsed} onClick={() => setCollapsed(!collapsed)}>
              {collapsed ? <PanelLeftOpen size={20} aria-hidden="true" /> : <PanelLeftClose size={20} aria-hidden="true" />}
            </button>}
        </div>
        <nav aria-label="Workspace" onClick={(event) => {
          if (!(event.target instanceof Element && event.target.closest('.admin-nav-link'))) return
          changeProfile(false)
          if (drawerOpen) {
            setOpen(false)
            requestAnimationFrame(() => {
              if (document.activeElement === document.body || document.activeElement?.closest('.admin-sidebar')) {
                document.querySelector<HTMLElement>('.admin-main h1')?.focus()
              }
            })
          }
        }}>{navigation}{extraNavigation}</nav>
        <ProfileMenu name={account?.displayName ?? name} role={displayRole} onSignedOut={onSignedOut} onOpenProfile={() => {
          setOpen(false)
          changeProfile(true)
          requestAnimationFrame(() => document.getElementById('access-heading')?.focus())
        }} />
      </aside>
      {drawerOpen && <div className="sidebar-backdrop" aria-hidden="true" onClick={closeDrawer} />}
      <div className="admin-workspace" inert={drawerOpen}>
        <div className="admin-topbar">
          {compact && <button ref={menuButton} className="workspace-menu-button" type="button" aria-label="Open navigation"
            aria-expanded={drawerOpen} aria-controls="workspace-sidebar" onClick={() => setOpen(true)}><Menu size={20} aria-hidden="true" /></button>}
        </div>
        <main className="admin-main">
          <div hidden={showProfile}>{children}</div>
          {showProfile && account && <section className="directory-card workspace-profile">
            <AccountPage account={account} />
            <button type="button" className="secondary-button" onClick={() => {
              changeProfile(false)
              requestAnimationFrame(() => document.querySelector<HTMLElement>('.admin-main h1')?.focus())
            }}>Back to workspace</button>
          </section>}
        </main>
      </div>
    </div>
  )
}
