/** The staff roles as the API names them (Roles in LabFlow.Application). */
export const StaffRoles = {
  Administrator: 'Administrator',
  LabEmployee: 'LabEmployee',
  Technician: 'Technician',
} as const

const roleLabels: Record<string, string> = {
  [StaffRoles.Administrator]: 'Administrator',
  [StaffRoles.LabEmployee]: 'Laborant',
  [StaffRoles.Technician]: 'Teknik',
}

/** The Albanian label of a role; an unknown role is shown as the API sends it. */
export function roleLabel(role: string): string {
  return roleLabels[role] ?? role
}
