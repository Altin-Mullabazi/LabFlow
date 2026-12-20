/** Response of POST /api/staff/auth/login. */
export interface StaffAuthToken {
  accessToken: string
  expiresAtUtc: string
}

/**
 * Response of GET /api/employees/me. The role and the permissions are the current state of the account, read by the
 * API on every request; they are never read from the token.
 */
export interface StaffProfile {
  employeeId: number
  fullName: string
  email: string
  role: string
  specialization: string | null
  permissions: string[]
}
