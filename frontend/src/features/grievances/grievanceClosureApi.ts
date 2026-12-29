import { tabFetch } from '../../shared/tabSession'
import { readJsonResponse, writeWithCsrf } from '../../shared/api'
import type { SharedGrievanceOutcome } from './api'

export type ClosureItem = {
  reference: string
  subject: string
  department: string | null
  approvedAt: string
  shared: boolean
}

export type ClosureDetails = Omit<ClosureItem, 'shared'> & {
  reviewId: string
  category: string | null
  approvedProposal: string
  publication: SharedGrievanceOutcome | null
}

const root = '/api/grievance-closures'
const denied = 'You need Grievance Reviewer access for this workspace.'

export async function getClosureQueue(signal: AbortSignal) {
  return readJsonResponse<ClosureItem[]>(await tabFetch(root, { signal, cache: 'no-store' }), denied)
}

export async function getClosureCase(reference: string, signal: AbortSignal) {
  return readJsonResponse<ClosureDetails>(
    await tabFetch(`${root}/${encodeURIComponent(reference)}`, { signal, cache: 'no-store' }), denied,
  )
}

export async function shareOutcome(item: ClosureDetails, message: string) {
  const response = await writeWithCsrf(`${root}/${encodeURIComponent(item.reference)}/share`, { reviewId: item.reviewId, message })
  return readJsonResponse<SharedGrievanceOutcome>(response, denied)
}

export async function closeGrievance(item: ClosureDetails) {
  const response = await writeWithCsrf(`${root}/${encodeURIComponent(item.reference)}/close`, { reviewId: item.reviewId })
  return readJsonResponse<{ status: 'Closed'; closedAt: string }>(response, denied)
}
