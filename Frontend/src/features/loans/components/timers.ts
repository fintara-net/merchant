import { useEffect, useRef, useState } from 'react'

/**
 * The current time, ticking every second and corrected for the gap between this computer's clock
 * and the server's, so countdowns match the server.
 */
export function useServerNow(serverTime: string | undefined) {
  const skew = useRef(0)
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    if (serverTime) skew.current = Date.parse(serverTime) - Date.now()
  }, [serverTime])
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now() + skew.current), 1000)
    return () => window.clearInterval(timer)
  }, [])
  return now
}

const NOT_YET = Symbol('not yet')

/** True once `ms` have passed since the component appeared (or `key` changed) */
export function useElapsed(ms: number, key?: unknown) {
  const [elapsedFor, setElapsedFor] = useState<unknown>(NOT_YET)
  useEffect(() => {
    const timer = window.setTimeout(() => setElapsedFor(key), ms)
    return () => window.clearTimeout(timer)
  }, [ms, key])
  return elapsedFor === key
}
