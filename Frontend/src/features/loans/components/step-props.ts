import type { Application } from '../types'

export interface StepProps {
  app: Application
  /** Runs a step call and shows the application it returns */
  run: (call: () => Promise<Application>) => Promise<Application>
  reload: () => Promise<unknown>
}

export const errorMessage = (error: unknown) =>
  error instanceof Error ? error.message : 'Something went wrong. Please try again.'
