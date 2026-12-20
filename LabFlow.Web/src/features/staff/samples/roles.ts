import { StaffRoles } from '../roles'

/** Who may do what on the sample screens; the server checks the same roles, the UI only hides what it refuses. */
export const sampleRoles = {
  read: [StaffRoles.LabEmployee, StaffRoles.Technician, StaffRoles.Administrator] as string[],
  register: [StaffRoles.LabEmployee, StaffRoles.Technician] as string[],
  receive: [StaffRoles.LabEmployee, StaffRoles.Technician] as string[],
  close: [StaffRoles.LabEmployee] as string[],
  assign: [StaffRoles.LabEmployee, StaffRoles.Administrator] as string[],
}

export const can = (role: string | null, allowed: string[]): boolean => role !== null && allowed.includes(role)
