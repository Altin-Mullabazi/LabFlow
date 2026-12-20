import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { ProgressStepper } from './ProgressStepper'
import { mount, unmount, type Mounted } from './testUtils'

const steps = ['E kërkuar', 'Mostra u pranua', 'Në procesim', 'E përfunduar']
let m: Mounted

beforeEach(() => {
  m = mount()
})

afterEach(() => unmount(m))

const items = () => [...m.container.querySelectorAll('li')]

describe('ProgressStepper', () => {
  it('marks the steps before the current one done and the current one with aria-current', async () => {
    await act(async () => m.root.render(<ProgressStepper steps={steps} current={1} label="Ecuria: Glukoza" />))

    expect(m.container.querySelector('ol')?.getAttribute('aria-label')).toBe('Ecuria: Glukoza')
    expect(items().map((li) => li.className)).toEqual([
      'stepper-step stepper-done',
      'stepper-step stepper-current',
      'stepper-step stepper-upcoming',
      'stepper-step stepper-upcoming',
    ])
    expect(items().map((li) => li.getAttribute('aria-current'))).toEqual([null, 'step', null, null])
    expect(m.container.querySelector('[aria-current=step] .stepper-label')?.textContent).toBe(
      'Hapi 2 nga 4 (aktual): Mostra u pranua',
    )
    expect(items()[0].querySelector('.stepper-label')?.textContent).toBe('Hapi 1 nga 4 (i kryer): E kërkuar')
    expect(items()[0].querySelector('svg')).not.toBeNull()
    expect(items()[3].querySelector('.stepper-marker')?.textContent).toBe('4')
  })

  it('marks every step done when current is past the end', async () => {
    await act(async () => m.root.render(<ProgressStepper steps={steps} current={4} label="Ecuria" />))

    expect(items().every((li) => li.classList.contains('stepper-done'))).toBe(true)
    expect(m.container.querySelector('[aria-current]')).toBeNull()
  })
})
