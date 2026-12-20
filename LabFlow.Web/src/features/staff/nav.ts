import { StaffRoles } from './roles'

/** A link of the staff navigation. Without roles every staff member sees it; with roles only those roles. */
export interface StaffNavItem {
  to: string
  label: string
  roles?: string[]
}

/**
 * The navigation of the staff pages, shown by StaffLayout in this order. Each module adds its own items here;
 * StaffLayout does not change.
 */
export const staffNavItems: StaffNavItem[] = [
  { to: '/staff', label: 'Ballina' },
  { to: '/staff/samples', label: 'Mostrat', roles: [StaffRoles.LabEmployee, StaffRoles.Technician, StaffRoles.Administrator] },
  { to: '/staff/worklist', label: 'Lista ime e punës', roles: [StaffRoles.Technician] },
  { to: '/staff/validation', label: 'Validimi', roles: [StaffRoles.Technician] },
  { to: '/staff/worklists', label: 'Lista e punës e punonjësit', roles: [StaffRoles.LabEmployee, StaffRoles.Administrator] },
  { to: '/staff/employees', label: 'Punonjësit', roles: [StaffRoles.Administrator] },
]

/** The items a role may see; without a role only the items open to everyone. */
export function navItemsFor(role: string | null, items: StaffNavItem[] = staffNavItems): StaffNavItem[] {
  return items.filter((item) => !item.roles || (role !== null && item.roles.includes(role)))
}
