import { tabFetch } from '../../shared/tabSession'
import { readJsonResponse, writeWithCsrf } from '../../shared/api'
import type { GrievanceTargets } from './GrievanceTargetDate'

export type AssignedCase = {
  reference: string
  subject: string
  category: string | null
  department: string | null
  status: 'Assigned' | 'Investigating' | 'AwaitingReview' | 'Resolved' | 'Closed'
  submittedAt: string
}

type Entry = { id: string; text: string; author: string }
export type CaseInvestigation = {
  case: AssignedCase
  description: string
  notes: (Entry & { createdAt: string })[]
  proposals: (Entry & { submittedAt: string })[]
  reviews: { proposalId: string; approved: boolean; feedback: string | null; reviewedAt: string; reviewer: string }[]
  targets: GrievanceTargets
}

const root = '/api/grievance-cases'
const denied = 'You need Case Officer access for this workspace.'

export async function getAssignedCases(signal: AbortSignal) {
  return readJsonResponse<AssignedCase[]>(await tabFetch(root, { signal, cache: 'no-store' }), denied)
}

export async function getInvestigation(reference: string, signal: AbortSignal) {
  const response = await tabFetch(`${root}/${encodeURIComponent(reference)}`, { signal, cache: 'no-store' })
  return readJsonResponse<CaseInvestigation>(response, denied)
}

export async function saveInvestigationEntry(reference: string, kind: 'notes' | 'outcomes', text: string) {
  const response = await writeWithCsrf(`${root}/${encodeURIComponent(reference)}/${kind}`, { text })
  return readJsonResponse<{ status: AssignedCase['status'] }>(response, denied)
}

export const investigationStatus = {
  Assigned: 'Assigned',
  Investigating: 'Investigating',
  AwaitingReview: 'Awaiting review',
  Resolved: 'Resolved',
  Closed: 'Closed',
}
