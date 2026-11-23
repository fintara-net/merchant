import type { Application } from '../types'

/** Everything a step screen gets */
export interface StepProps {
  app: Application
  /** Runs a step call and shows the application it returns */
  run: (call: () => Promise<Application>) => Promise<Application>
  /** Fetches the application again */
  reload: () => Promise<unknown>
}

export const errorMessage = (error: unknown) =>
  error instanceof Error ? error.message : 'Something went wrong. Please try again.'
