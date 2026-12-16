import type { ReactNode } from 'react'
import { WorkspaceLayout } from './WorkspaceLayout'

export type AdminSection = 'users' | 'departments' | 'grievance-categories' | 'workflow-deadlines' | 'reporting' | 'audit'

type AdminLayoutProps = {
  children: ReactNode
  name: string
  onSignedOut: () => void
  onOpenCompliance?: () => void
  onOpenTasks?: () => void
  onOpenGrievances?: () => void
  onOpenIntake?: () => void
  section: AdminSection
  onSectionChange: (section: AdminSection) => void
}

export function AdminLayout({
  children, name, onSignedOut, onOpenCompliance, onOpenTasks, onOpenGrievances, onOpenIntake, section, onSectionChange,
}: AdminLayoutProps) {
  return (
    <WorkspaceLayout name={name} role="System Administrator" onSignedOut={onSignedOut}
      navigation={(
        <>
          <div className="admin-priority-nav" role="group" aria-label="Users and departments">
            <button className="admin-nav-link" type="button" aria-current={section === 'users' ? 'page' : undefined}
              onClick={() => onSectionChange('users')}>User management</button>
            <button className="admin-nav-link" type="button" aria-current={section === 'departments' ? 'page' : undefined}
              onClick={() => onSectionChange('departments')}>Departments</button>
          </div>
          <button className="admin-nav-link" type="button" aria-current={section === 'grievance-categories' ? 'page' : undefined}
            onClick={() => onSectionChange('grievance-categories')}>Grievance categories</button>
          <button className="admin-nav-link" type="button" aria-current={section === 'workflow-deadlines' ? 'page' : undefined}
            onClick={() => onSectionChange('workflow-deadlines')}>Workflow deadlines</button>
          <button className="admin-nav-link" type="button" aria-current={section === 'reporting' ? 'page' : undefined}
            onClick={() => onSectionChange('reporting')}>Reporting</button>
          <button className="admin-nav-link" type="button" aria-current={section === 'audit' ? 'page' : undefined}
            onClick={() => onSectionChange('audit')}>Audit log</button>
          {onOpenCompliance && <button className="admin-nav-link" type="button" onClick={onOpenCompliance}>Obligation register</button>}
          {onOpenTasks && <button className="admin-nav-link" type="button" onClick={onOpenTasks}>My Tasks</button>}
          {onOpenGrievances && <button className="admin-nav-link" type="button" onClick={onOpenGrievances}>My grievances</button>}
          {onOpenIntake && <button className="admin-nav-link" type="button" onClick={onOpenIntake}>Intake queue</button>}
        </>
      )}>
      {children}
    </WorkspaceLayout>
  )
}
