import { staffRequest } from '../api'
import type { CreatedEmployee, EmployeeDetail, NewEmployee } from './types'

/** Staff administration calls (Administrator only), with the token of the staff session. */

export function listEmployees(signal?: AbortSignal): Promise<EmployeeDetail[]> {
  return staffRequest('/api/employees', { signal })
}

export function getEmployee(id: number, signal?: AbortSignal): Promise<EmployeeDetail> {
  return staffRequest(`/api/employees/${id}`, { signal })
}

export function createEmployee(employee: NewEmployee): Promise<CreatedEmployee> {
  return staffRequest('/api/employees', { method: 'POST', body: employee })
}

export function updateEmployee(
  id: number,
  profile: { fullName: string; email: string; specialization: string | null },
): Promise<void> {
  return staffRequest(`/api/employees/${id}`, { method: 'PUT', body: profile })
}

export function changeRole(id: number, role: string): Promise<void> {
  return staffRequest(`/api/employees/${id}/role`, { method: 'POST', body: { role } })
}

/** The only permission the API knows (Permissions.CanReopenAnalysis). */
export const canReopenAnalysis = 'CanReopenAnalysis'

export function setPermission(id: number, permission: string, granted: boolean): Promise<void> {
  return staffRequest(`/api/employees/${id}/permissions`, { method: 'POST', body: { permission, granted } })
}

export function deactivateEmployee(id: number): Promise<void> {
  return staffRequest(`/api/employees/${id}/deactivate`, { method: 'POST' })
}

export function activateEmployee(id: number): Promise<void> {
  return staffRequest(`/api/employees/${id}/activate`, { method: 'POST' })
}
