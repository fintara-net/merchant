import { useEffect, useRef } from 'react'

/**
 * Tells the onboarding page whether a step has changes that aren't saved yet, so it can ask
 * before leaving. A step that closes counts as clean again.
 */
export function useReportDirty(dirty: boolean, onDirtyChange?: (dirty: boolean) => void) {
  // The latest callback, so changing the page's handler doesn't re-run the effects
  const report = useRef(onDirtyChange)
  useEffect(() => {
    report.current = onDirtyChange
  })

  useEffect(() => {
    report.current?.(dirty)
  }, [dirty])

  useEffect(() => () => report.current?.(false), [])
}
