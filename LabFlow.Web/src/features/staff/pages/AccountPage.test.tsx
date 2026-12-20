import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { button, inFifteenMinutes, mount, renderRoutes, typeInto, unmount, type Mounted } from '../../portal/testUtils'
import { callsTo, routeFetch, status } from '../samples/testRoutes'
import { clearSession, saveProfile, saveSession } from '../session'
import { testProfile } from '../testData'
import { AccountPage } from './AccountPage'

let m: Mounted
const routes = [{ path: '/staff/account', element: <AccountPage /> }]

beforeEach(() => {
  m = mount()
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile())
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
})

const input = (id: string) => m.container.querySelector<HTMLInputElement>(`#${id}`)!
const values = () => ['current-password', 'new-password', 'repeat-password'].map((id) => input(id).value)

async function submit(current = 'Old-Pass-123!', next = 'New-Pass-456!', repeat = next) {
  await act(async () => typeInto(input('current-password'), current))
  await act(async () => typeInto(input('new-password'), next))
  await act(async () => typeInto(input('repeat-password'), repeat))
  await act(async () => button(m.container, 'Ndrysho fjalëkalimin').click())
}

describe('AccountPage', () => {
  it('changes the password and clears the fields', async () => {
    const fetchMock = routeFetch({ 'POST /api/staff/auth/change-password': status(204) })
    await renderRoutes(m, routes, '/staff/account')
    expect(input('new-password').getAttribute('autocomplete')).toBe('new-password')

    await submit()

    await vi.waitFor(() => expect(m.container.textContent).toContain('Fjalëkalimi u ndryshua.'))
    expect(values()).toEqual(['', '', ''])
    expect(callsTo(fetchMock, 'POST /api/staff/auth/change-password')[0][1]?.body).toBe(
      '{"currentPassword":"Old-Pass-123!","newPassword":"New-Pass-456!"}',
    )
  })

  it('says when the current password is wrong', async () => {
    routeFetch({
      'POST /api/staff/auth/change-password': status(400, {
        status: 400,
        title: 'Invalid request',
        detail: 'The current password is not correct.',
      }),
    })
    await renderRoutes(m, routes, '/staff/account')

    await submit()

    await vi.waitFor(() => expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Fjalëkalimi aktual nuk është i saktë.'))
    expect(values()).toEqual(['', '', ''])
  })

  it('lists the broken password rules', async () => {
    routeFetch({
      'POST /api/staff/auth/change-password': status(400, {
        status: 400,
        title: 'Invalid request',
        detail:
          "The new password is not valid: Passwords must be at least 10 characters. Passwords must have at least one digit ('0'-'9'). Passwords must have at least one non alphanumeric character.",
      }),
    })
    await renderRoutes(m, routes, '/staff/account')

    await submit('Old-Pass-123!', 'short', 'short')

    await vi.waitFor(() => expect(m.container.querySelectorAll('[role=alert] li')).toHaveLength(3))
    expect([...m.container.querySelectorAll('[role=alert] li')].map((li) => li.textContent)).toEqual([
      'Të paktën 10 karaktere.',
      'Të paktën një shifër (0–9).',
      'Të paktën një simbol (jo shkronjë e as shifër).',
    ])
    expect(m.container.querySelector('[role=alert] p')?.textContent).toBe('Fjalëkalimi i ri nuk plotëson rregullat:')
  })

  it('refuses different new passwords without calling the API', async () => {
    const fetchMock = routeFetch({})
    await renderRoutes(m, routes, '/staff/account')

    await submit('Old-Pass-123!', 'New-Pass-456!', 'New-Pass-457!')

    expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Fjalëkalimet e reja nuk përputhen.')
    expect(fetchMock).not.toHaveBeenCalled()
  })
})
