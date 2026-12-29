import { tabFetch } from '../../shared/tabSession'
import { readJsonResponse } from '../../shared/api'
import type { TaskStatus } from '../compliance/api'

export type DeadlineFilter = 'all' | 'overdue' | 'next7'
export type StatusCount = { status: string; count: number }
type Deadline = { id: string; title: string; department: string; dueDate: string; status: TaskStatus }

export type AdminReport = {
  asOf: string
  departments: { id: string; name: string }[]
  deadlineSummary: { overdue: number; dueNext7: number; total: number }
  taskStatuses: StatusCount[]
  grievanceStatuses: StatusCount[]
  deadlines: { rows: Deadline[]; total: number; page: number; pageSize: number; lastPage: number }
}

export async function getAdminReport(
  asOf: string, department: string, deadlines: DeadlineFilter, page: number, signal: AbortSignal,
) {
  const query = new URLSearchParams({ asOf, department, deadlines, page: String(page) })
  return readJsonResponse<AdminReport>(await tabFetch(`/api/admin/reporting?${query}`, { cache: 'no-store', signal }),
    'You need System Administrator access to view reports.')
}

export type CasePage = {
  rows: {
    reference: string
    subject: string
    department: string
    category: string | null
    status: string
    submittedAt: string
    closedAt: string | null
  }[]
  total: number
  page: number
  lastPage: number
}

export async function getReportedGrievances(status: string, department: string, page: number, signal: AbortSignal) {
  const query = new URLSearchParams({ status, department, page: String(page) })
  return readJsonResponse<CasePage>(await tabFetch('/api/admin/reporting/grievances?' + query, { cache: 'no-store', signal }),
    'You need System Administrator access to view cases.')
}

export const grievanceLabels: Record<string, string> = {
  Open: 'Open',
  Submitted: 'Submitted',
  Acknowledged: 'Acknowledged',
  Assigned: 'Assigned',
  Investigating: 'Investigating',
  AwaitingReview: 'Awaiting review',
  Resolved: 'Resolved',
  Closed: 'Closed',
  Cancelled: 'Cancelled',
}
