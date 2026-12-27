import { readJsonResponse, writeWithCsrf } from '../../shared/api'
import type { GrievanceTargets } from './GrievanceTargetDate'

export type IntakeStatus = 'Submitted' | 'Acknowledged' | 'Assigned' | 'Investigating'
export type IntakeCase = {
  reference: string
  subject: string
  category: string | null
  departmentId: string | null
  status: IntakeStatus
  submittedAt: string
}
export type IntakeQueue = {
  cases: IntakeCase[]
  departments: { id: string; name: string }[]
  categories: { id: string; name: string; departmentId: string | null }[]
  allowsUnassigned: boolean
}
export type IntakeDetails = {
  assignmentId: string | null
  categoryReviewed: boolean
  case: IntakeCase
  description: string
  officers: { id: string; displayName: string; email: string }[]
  targets: GrievanceTargets
}

const path = '/api/grievance-intake'
const accessDenied = 'You don’t have Grievance Intake Officer access for this operation.'

function casePath(reference: string) {
  return `${path}/${encodeURIComponent(reference)}`
}

export async function getIntakeQueue(signal: AbortSignal) {
  return readJsonResponse<IntakeQueue>(await fetch(path, { cache: 'no-store', signal }), accessDenied)
}

export async function getIntakeCase(reference: string, signal: AbortSignal) {
  return readJsonResponse<IntakeDetails>(
    await fetch(casePath(reference), { cache: 'no-store', signal }), accessDenied,
  )
}

export async function acknowledgeCase(reference: string) {
  return readJsonResponse<{ status: 'Acknowledged' }>(
    await writeWithCsrf(`${casePath(reference)}/acknowledge`), accessDenied,
  )
}

export async function categorizeCase(item: IntakeCase, category: string, departmentId: string | null) {
  return readJsonResponse<{ category: string; departmentId: string | null }>(
    await writeWithCsrf(`${casePath(item.reference)}/category`, {
      category, departmentId, previousCategory: item.category, previousDepartmentId: item.departmentId,
    }, 'PUT'), accessDenied,
  )
}

export async function assignCase(item: IntakeCase, officerId: string, assignmentId: string | null) {
  return readJsonResponse<{ officerName: string; status: IntakeStatus }>(
    await writeWithCsrf(`${casePath(item.reference)}/assignment`, { officerId, assignmentId, departmentId: item.departmentId }),
    accessDenied,
  )
}
