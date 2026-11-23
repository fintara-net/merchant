import { Check } from 'lucide-react'
import { cn } from '@/lib/utils'
import { ONBOARDING_STEPS, type OnboardingStepKey } from '../onboarding'

interface OnboardingStepsProps {
  current: OnboardingStepKey
  /** Steps that have everything they need, from the server */
  completed: readonly string[]
  /** The merchant has been saved, so its other steps can be opened */
  started: boolean
  onSelect: (step: OnboardingStepKey) => void
}

/**
 * The onboarding steps: a list down the side on wider screens, a progress line on phones.
 * Other steps open once the company is saved; finished steps are ticked.
 */
export function OnboardingSteps({ current, completed, started, onSelect }: OnboardingStepsProps) {
  const index = Math.max(
    0,
    ONBOARDING_STEPS.findIndex((s) => s.key === current),
  )
  const currentLabel = ONBOARDING_STEPS.find((s) => s.key === current)?.label

  return (
    <nav aria-label="Onboarding steps">
      {/* Phone: where you are, and how far along */}
      <div className="md:hidden">
        <p className="text-sm font-semibold">
          Step {index + 1} of {ONBOARDING_STEPS.length}: {currentLabel}
        </p>
        <div className="mt-2 h-1 rounded-full bg-accent">
          <div
            className="h-1 rounded-full bg-primary"
            style={{ width: `${((index + 1) / ONBOARDING_STEPS.length) * 100}%` }}
          />
        </div>
      </div>

      {/* Tablet & desktop: every step */}
      <ol className="hidden flex-col gap-1 md:flex">
        {ONBOARDING_STEPS.map((step, i) => {
          const isCurrent = step.key === current
          const done = completed.includes(step.key) && !isCurrent
          const canOpen = !isCurrent && (step.key === 'company' || started)

          return (
            <li key={step.key}>
              <button
                type="button"
                disabled={!canOpen}
                aria-current={isCurrent ? 'step' : undefined}
                onClick={() => onSelect(step.key)}
                className={cn(
                  'flex w-full items-start gap-3 rounded-md px-3 py-2.5 text-left',
                  isCurrent && 'bg-brand-gradient text-white',
                  canOpen && 'hover:bg-accent',
                  !canOpen && !isCurrent && 'cursor-default',
                )}
              >
                <span
                  className={cn(
                    'mt-0.5 flex size-6 shrink-0 items-center justify-center rounded-full border text-xs font-semibold',
                    isCurrent && 'border-white bg-white text-primary',
                    done && 'border-primary text-primary',
                    !isCurrent && !done && 'border-border text-muted',
                  )}
                >
                  {done ? <Check className="size-3.5" aria-label="Done" /> : i + 1}
                </span>
                <span className="min-w-0">
                  <span
                    className={cn('block text-sm font-medium', !isCurrent && !done && 'text-muted')}
                  >
                    {step.label}
                  </span>
                  <span className={cn('block text-xs', isCurrent ? 'text-white' : 'text-muted')}>
                    {step.hint}
                  </span>
                </span>
              </button>
            </li>
          )
        })}
      </ol>
    </nav>
  )
}
