import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { mount, unmount, type Mounted } from '../features/portal/testUtils'
import { usePageTitle } from './usePageTitle'

function Page({ title }: { title: string }) {
  usePageTitle(title)
  return null
}

let m: Mounted

beforeEach(() => {
  m = mount()
})

afterEach(() => unmount(m))

describe('usePageTitle', () => {
  it('sets "<title> · LabFlow" and follows a new title', async () => {
    await act(async () => m.root.render(<Page title="Raportet e mia" />))
    expect(document.title).toBe('Raportet e mia · LabFlow')

    await act(async () => m.root.render(<Page title="Analizat e mia" />))
    expect(document.title).toBe('Analizat e mia · LabFlow')
  })
})
