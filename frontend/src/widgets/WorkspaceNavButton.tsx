import type { ButtonHTMLAttributes } from 'react'
import { BarChart3, Building2, ClipboardCheck, ClipboardList, Clock, FileCheck, Inbox, ListChecks, MessageSquareWarning, ScrollText, Send, Settings, Tags, Users } from 'lucide-react'

const icons = {
  'User management': Users,
  Departments: Building2,
  'Grievance categories': Tags,
  'Workflow deadlines': Clock,
  Reporting: BarChart3,
  'Audit log': ScrollText,
  Administration: Settings,
  'Obligation register': ClipboardList,
  'Review queue': ClipboardCheck,
  'My Tasks': ListChecks,
  'My grievances': MessageSquareWarning,
  'Submit grievance': Send,
  'Intake queue': Inbox,
  'Assigned cases': ClipboardList,
  'Grievance review queue': ClipboardCheck,
  'Grievance closure': FileCheck,
}

export function WorkspaceNavButton({ children, ...props }: Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'children'> & { children: string }) {
  const label = children.trim()
  const Icon = icons[label as keyof typeof icons] ?? ClipboardList
  return (
    <button className="admin-nav-link" type="button" title={label} aria-label={label} {...props}>
      <Icon size={20} aria-hidden="true" /><span>{label}</span>
    </button>
  )
}
