import { tabFetch } from '../../shared/tabSession'
import { readJsonResponse, writeWithCsrf } from '../../shared/api'

export type TaskStatus = 'Assigned' | 'InProgress' | 'AwaitingReview' | 'ChangesRequested' | 'Completed'
export type Evidence = { id: string; fileName: string; note: string | null; submittedAt: string }
export type ReviewDecision = 'Approved' | 'ChangesRequested'
export type ReviewDetails = { decision: ReviewDecision; note: string | null; reviewedAt: string }
export type Department = { id: string; name: string }
export type Assignee = { id: string; displayName: string; email: string; departmentId: string }
export type ComplianceTask = {
  id: string
  ownerId: string
  ownerName: string
  dueDate: string
  status: TaskStatus
  progressNote: string | null
  evidence: Evidence[]
}
export type Obligation = {
  id: string
  departmentId: string
  title: string
  description: string
  sourceReference: string | null
  tasks: ComplianceTask[]
}
export type Register = { departments: Department[]; assignees: Assignee[]; obligations: Obligation[] }
export type ObligationInput = Pick<Obligation, 'departmentId' | 'title' | 'description' | 'sourceReference'>

const compliancePath = '/api/compliance'

function readResponse<T>(response: Response): Promise<T> {
  return readJsonResponse<T>(response, 'You don’t have Compliance Manager access for this operation.')
}

export async function getRegister(signal: AbortSignal) {
  return readResponse<Register>(await tabFetch(`${compliancePath}/register`, { cache: 'no-store', signal }))
}

export async function createObligation(form: ObligationInput) {
  return readResponse<Obligation>(await writeWithCsrf(`${compliancePath}/obligations`, form))
}

export async function assignTask(obligationId: string, ownerId: string, dueDate: string) {
  return readResponse<ComplianceTask>(
    await writeWithCsrf(`${compliancePath}/obligations/${obligationId}/tasks`, { ownerId, dueDate }),
  )
}

export async function reassignTask(obligationId: string, taskId: string, ownerId: string) {
  return readResponse<Pick<ComplianceTask, 'ownerId' | 'ownerName'>>(
    await writeWithCsrf(`${compliancePath}/obligations/${obligationId}/tasks/${taskId}/owner`, { ownerId }, 'PUT'),
  )
}
