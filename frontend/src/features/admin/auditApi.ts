import { tabFetch } from '../../shared/tabSession'
import { readJsonResponse } from '../../shared/api'

export type AuditWorkflow = 'compliance' | 'grievance' | 'administration'
export type AuditFilter = { workflow: AuditWorkflow | ''; reference: string; status: string }
type AuditChange = { field: string; newValue: string | null; previousValue: string | null }
type AuditEvent = {
  id: number
  actorId: string | null
  actorName: string
  occurredAt: string
  workflow: AuditWorkflow
  stage?: string | null
  action: string
  targetType: string
  reference: string
  changes: AuditChange[]
}
export type AuditPage = { events: AuditEvent[]; nextBefore: number | null }

export async function getAuditLog(filter: AuditFilter, before: number | null, signal: AbortSignal, latest = false) {
  const query = new URLSearchParams(filter)
  if (latest) query.set('latest', 'true')
  if (before !== null) query.set('before', String(before))
  const response = await tabFetch(`/api/admin/audit-log?${query}`, { cache: 'no-store', signal })
  return readJsonResponse<AuditPage>(response, 'You need System Administrator access to view the audit log.')
}
