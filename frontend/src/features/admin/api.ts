import { tabFetch } from '../../shared/tabSession'
import { readJsonResponse, writeWithCsrf } from '../../shared/api'

export type CatalogEntry = { id: string; name: string }
export type ManagedDepartment = CatalogEntry & { escalationContactName: string | null; escalationContactEmail: string | null }
export type ManagedGrievanceCategory = CatalogEntry & { isActive: boolean; departmentId: string | null }
export type DeadlinePolicy = {
  complianceReminderDays: number; acknowledgmentHours: number; resolutionHours: number; timeZoneId: string
}
export type DeadlineSettings = {
  policy: DeadlinePolicy
  timeZones: string[]
  emailEnabled: boolean
  deliveries: { kind: string; reference: string; occurrence: string; attempts: number; lastAttemptAt: string; sentAt: string | null }[]
}
export type RoleGrant = { roleId: string; name: string; departmentId: string | null }
export type ManagedUser = {
  id: string
  displayName: string
  email: string
  isActive: boolean
  departmentId: string | null
  openTasks: number
  openCases: number
  roles: RoleGrant[]
}

export type AdminDirectory = {
  users: ManagedUser[]
  roles: CatalogEntry[]
  departments: ManagedDepartment[]
}

const adminPath = '/api/admin'

function readResponse<T>(response: Response): Promise<T> {
  return readJsonResponse<T>(response, 'Only a System Administrator can manage these settings.')
}

async function get<T>(path: string, signal: AbortSignal) {
  return readResponse<T>(await tabFetch(`${adminPath}/${path}`, { cache: 'no-store', signal }))
}

export async function getDirectory(signal: AbortSignal): Promise<AdminDirectory> {
  const [users, roles, departments] = await Promise.all([
    get<ManagedUser[]>('users', signal),
    get<CatalogEntry[]>('roles', signal),
    get<ManagedDepartment[]>('departments', signal),
  ])
  return { users, roles, departments }
}

export type StaffInvitation = {
  id: string
  email: string
  departmentId: string | null
  departmentName: string | null
  roleId: string | null
  roleName: string | null
  expiresAt: string
  status: 'Pending' | 'Accepted' | 'Expired' | 'Cancelled'
}

export function getStaffInvitations(signal: AbortSignal) {
  return get<StaffInvitation[]>('staff-invitations', signal)
}

export async function inviteStaff(email: string, departmentId: string | null, roleId: string | null) {
  return readResponse<{ email: string }>(await writeWithCsrf(`${adminPath}/staff-invitations`, { email, departmentId, roleId }))
}

export async function cancelStaffInvitation(id: string) {
  return readResponse<{ id: string }>(await writeWithCsrf(`${adminPath}/staff-invitations/${id}/cancel`))
}

export async function createDepartment(name: string) {
  return readResponse<ManagedDepartment>(await writeWithCsrf(`${adminPath}/departments`, { name }))
}

export async function setEscalationContact(departmentId: string, name: string, email: string) {
  return readResponse<ManagedDepartment>(await writeWithCsrf(`${adminPath}/departments/${departmentId}/escalation-contact`,
    { name: name.trim() || null, email: email.trim() || null }, 'PUT'))
}

export function getGrievanceCategories(signal: AbortSignal) {
  return get<ManagedGrievanceCategory[]>('grievance-categories', signal)
}

export async function createGrievanceCategory(name: string, departmentId: string | null) {
  return readResponse<ManagedGrievanceCategory>(await writeWithCsrf(`${adminPath}/grievance-categories`, { name, departmentId }))
}

export async function updateGrievanceCategory(id: string, name: string, isActive: boolean, departmentId: string | null) {
  return readResponse<ManagedGrievanceCategory>(await writeWithCsrf(`${adminPath}/grievance-categories/${id}`,
    { name, isActive, departmentId, clearDepartment: !departmentId }, 'PUT'))
}

export function getDeadlineSettings(signal: AbortSignal) {
  return get<DeadlineSettings>('workflow-deadlines', signal)
}

export async function saveDeadlineSettings(policy: DeadlinePolicy) {
  return readResponse<DeadlinePolicy>(await writeWithCsrf(`${adminPath}/workflow-deadlines`, policy, 'PUT'))
}

export async function setUserDepartment(userId: string, departmentId: string | null) {
  return readResponse<{ userId: string; departmentId: string | null }>(
    await writeWithCsrf(`${adminPath}/users/${userId}/department`, { departmentId }, 'PUT'),
  )
}

export async function assignRole(userId: string, roleId: string, departmentId: string | null) {
  return readResponse<RoleGrant>(await writeWithCsrf(`${adminPath}/users/${userId}/roles`, {
    roleId, departmentId,
  }))
}

export function roleLabel(name: string) {
  return name.replace(/([a-z])([A-Z])/g, '$1 $2')
}
export async function revokeRole(userId: string, grant: RoleGrant) {
  return readResponse<RoleGrant>(await writeWithCsrf(`${adminPath}/users/${userId}/roles/revoke`, {
    roleId: grant.roleId, departmentId: grant.departmentId,
  }))
}

export async function setStaffActive(userId: string, isActive: boolean) {
  return readResponse<{ userId: string; isActive: boolean }>(await writeWithCsrf(`${adminPath}/users/${userId}/active`, { isActive }, 'PUT'))
}
