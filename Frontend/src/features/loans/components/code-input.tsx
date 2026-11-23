import { useEffect, useRef, type ClipboardEvent, type KeyboardEvent } from 'react'

/**
 * One box per digit of the code the customer reads out. Typing moves to the next box, Backspace
 * to the previous, pasting fills them all, and Enter submits. Empty boxes take the focus back.
 */
export function CodeInput({
  digits,
  onChange,
  onEnter,
  disabled = false,
}: {
  /** One entry per box ('' when empty); its length sets the number of boxes */
  digits: string[]
  onChange: (digits: string[]) => void
  onEnter?: () => void
  disabled?: boolean
}) {
  const inputs = useRef<(HTMLInputElement | null)[]>([])
  const length = digits.length
  const empty = digits.every((d) => d === '')

  useEffect(() => {
    if (empty && !disabled) inputs.current[0]?.focus()
  }, [empty, disabled])

  const onInput = (i: number, value: string) => {
    const digit = value.replace(/\D/g, '').slice(-1)
    onChange(digits.map((d, j) => (j === i ? digit : d)))
    if (digit && i < length - 1) inputs.current[i + 1]?.focus()
  }

  const onKeyDown = (i: number, e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Backspace' && !digits[i] && i > 0) inputs.current[i - 1]?.focus()
    if (e.key === 'Enter') onEnter?.()
  }

  const onPaste = (e: ClipboardEvent<HTMLDivElement>) => {
    const text = e.clipboardData.getData('text').replace(/\D/g, '').slice(0, length)
    if (!text) return
    e.preventDefault()
    onChange(Array.from({ length }, (_, j) => text[j] ?? ''))
    inputs.current[Math.min(text.length, length - 1)]?.focus()
  }

  return (
    <div className="my-2 flex gap-2" onPaste={onPaste}>
      {digits.map((digit, i) => (
        <input
          key={i}
          ref={(el) => {
            inputs.current[i] = el
          }}
          value={digit}
          inputMode="numeric"
          maxLength={1}
          aria-label={`Digit ${i + 1}`}
          autoComplete={i === 0 ? 'one-time-code' : 'off'}
          disabled={disabled}
          onChange={(e) => onInput(i, e.target.value)}
          onKeyDown={(e) => onKeyDown(i, e)}
          className="size-11 rounded-md border border-border bg-surface text-center text-lg font-semibold tabular-nums focus-visible:border-ring focus-visible:outline-2 focus-visible:outline-ring/25 disabled:bg-surface-sunken sm:size-12"
        />
      ))}
    </div>
  )
}
