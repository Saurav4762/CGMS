import { WorkspaceNavButton } from './WorkspaceNavButton'
import type { ReactNode } from 'react'
import { WorkspaceLayout } from './WorkspaceLayout'

export type AdminSection = 'users' | 'departments' | 'grievance-categories' | 'workflow-deadlines' | 'reporting' | 'audit' | 'student-roster'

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
          <WorkspaceNavButton aria-current={section === 'users' ? 'page' : undefined}
            onClick={() => onSectionChange('users')}>User management</WorkspaceNavButton>
          <WorkspaceNavButton aria-current={section === 'departments' ? 'page' : undefined}
            onClick={() => onSectionChange('departments')}>Departments</WorkspaceNavButton>
          <WorkspaceNavButton aria-current={section === 'student-roster' ? 'page' : undefined}
            onClick={() => onSectionChange('student-roster')}>Student roster</WorkspaceNavButton>
          <WorkspaceNavButton aria-current={section === 'grievance-categories' ? 'page' : undefined}
            onClick={() => onSectionChange('grievance-categories')}>Grievance categories</WorkspaceNavButton>
          <WorkspaceNavButton aria-current={section === 'workflow-deadlines' ? 'page' : undefined}
            onClick={() => onSectionChange('workflow-deadlines')}>Workflow deadlines</WorkspaceNavButton>
          <WorkspaceNavButton aria-current={section === 'reporting' ? 'page' : undefined}
            onClick={() => onSectionChange('reporting')}>Reporting</WorkspaceNavButton>
          <WorkspaceNavButton aria-current={section === 'audit' ? 'page' : undefined}
            onClick={() => onSectionChange('audit')}>Audit log</WorkspaceNavButton>
          {onOpenCompliance && <WorkspaceNavButton onClick={onOpenCompliance}>Obligation register</WorkspaceNavButton>}
          {onOpenTasks && <WorkspaceNavButton onClick={onOpenTasks}>My Tasks</WorkspaceNavButton>}
          {onOpenGrievances && <WorkspaceNavButton onClick={onOpenGrievances}>My grievances</WorkspaceNavButton>}
          {onOpenIntake && <WorkspaceNavButton onClick={onOpenIntake}>Intake queue</WorkspaceNavButton>}
        </>
      )}>
      {children}
    </WorkspaceLayout>
  )
}
