import type { StaffProfile } from './types'

/** A staff profile for tests; override what the test needs. */
export function testProfile(overrides: Partial<StaffProfile> = {}): StaffProfile {
  return {
    employeeId: 7,
    fullName: 'Arta Krasniqi',
    email: 'arta@labflow.test',
    role: 'LabEmployee',
    specialization: null,
    permissions: [],
    ...overrides,
  }
}
