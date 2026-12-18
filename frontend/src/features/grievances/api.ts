import { readJsonResponse, writeWithCsrf } from '../../shared/api'

export type CaseStatus = 'Submitted' | 'Acknowledged' | 'Under review' | 'Resolved' | 'Closed'
export type CaseSummary = { reference: string; subject: string; status: CaseStatus; submittedAt: string }
export type SharedGrievanceOutcome = { message: string; sharedAt: string }
export type CaseDetails = CaseSummary & {
  description: string
  category: string | null
  closedAt: string | null
  outcome: SharedGrievanceOutcome | null
}
export type FilerWorkspace = {
  categoryRoutes: { name: string; department: string | null }[]
  categories: string[]
  cases: CaseSummary[]
  departments: { id: string; name: string }[]
  allowsUnassigned: boolean
}
export type GrievanceSubmission = {
  submissionId: string
  subject: string
  description: string
  category: string | null
  departmentId: string | null
}

const path = '/api/grievances'
export const studentGrievancesPath = '/api/student-grievances'
const accessDenied = 'You need the Filer role for this operation.'

export async function getFilerWorkspace(signal: AbortSignal, endpoint = path) {
  return readJsonResponse<FilerWorkspace>(await fetch(endpoint, { cache: 'no-store', signal }), accessDenied)
}

export async function getCase(reference: string, signal: AbortSignal, endpoint = path) {
  return readJsonResponse<CaseDetails>(
    await fetch(`${endpoint}/${encodeURIComponent(reference)}`, { cache: 'no-store', signal }),
    accessDenied,
  )
}

export async function submitGrievance(submission: GrievanceSubmission, endpoint = path) {
  return readJsonResponse<CaseDetails>(await writeWithCsrf(endpoint, submission), accessDenied)
}
