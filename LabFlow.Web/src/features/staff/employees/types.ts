/** EmployeeDetail of GET /api/employees; role is "Administrator", "LabEmployee" or "Technician". */
export interface EmployeeDetail {
  employeeId: number
  personalNumber: string
  fullName: string
  email: string
  role: string
  specialization: string | null
  isActive: boolean
  canReopenAnalysis: boolean
}

export interface NewEmployee {
  personalNumber: string
  fullName: string
  email: string
  role: string
  specialization: string | null
}

/** Response of POST /api/employees: the temporary password is shown once and never stored. */
export interface CreatedEmployee {
  employeeId: number
  temporaryPassword: string
}
