import { useBlocker } from '@tanstack/react-router'
import { useRef, useState } from 'react'

/**
 * Asks before leaving a page whose form has unsaved changes: links, Back buttons, the
 * browser's back button, and (through the browser's own prompt) closing or reloading the tab.
 *
 * Call `allowNextNavigation()` just before moving on after a successful save, so that move
 * isn't stopped. Show a confirmation while `blocked`, then call `leave()` or `stay()`.
 */
export function useUnsavedChangesGuard() {
  const [dirty, setDirty] = useState(false)
  const justSaved = useRef(false)

  const blocker = useBlocker({
    shouldBlockFn: () => {
      if (justSaved.current) {
        justSaved.current = false
        return false
      }
      return dirty
    },
    enableBeforeUnload: () => dirty,
    withResolver: true,
  })

  return {
    setDirty,
    allowNextNavigation: () => {
      justSaved.current = true
    },
    blocked: blocker.status === 'blocked',
    leave: () => blocker.proceed?.(),
    stay: () => blocker.reset?.(),
  }
}
