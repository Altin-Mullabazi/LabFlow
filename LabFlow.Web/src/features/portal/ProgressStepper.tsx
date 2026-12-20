import { CheckIcon } from '../../shared/icons'

export interface ProgressStepperProps {
  /** The labels of the steps, in order. */
  steps: readonly string[]
  /** Index of the current step (0-based). Steps before it are done; a value past the end marks all done. */
  current: number
  /** Accessible name of the list, e.g. the analysis it belongs to. */
  label: string
}

/**
 * A horizontal stepper (vertical on narrow screens). Each step has visible text and a hidden "Hapi n nga N" prefix;
 * done steps get a check mark, the current one aria-current="step", so the state never depends on colour alone.
 */
export function ProgressStepper({ steps, current, label }: ProgressStepperProps) {
  return (
    <ol className="stepper" aria-label={label}>
      {steps.map((step, index) => {
        const state = index < current ? 'done' : index === current ? 'current' : 'upcoming'
        return (
          <li key={step} className={`stepper-step stepper-${state}`} aria-current={state === 'current' ? 'step' : undefined}>
            <span className="stepper-marker" aria-hidden="true">
              {state === 'done' ? <CheckIcon /> : index + 1}
            </span>
            <span className="stepper-label">
              <span className="visually-hidden">
                Hapi {index + 1} nga {steps.length}
                {state === 'done' ? ' (i kryer)' : state === 'current' ? ' (aktual)' : ''}:{' '}
              </span>
              {step}
            </span>
          </li>
        )
      })}
    </ol>
  )
}
