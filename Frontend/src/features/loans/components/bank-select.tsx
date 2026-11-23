import { Check, ChevronDown } from 'lucide-react'
import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react'
import { fieldControl } from '@/components/ui/input'
import { cn } from '@/lib/utils'
import { BankBadge } from './bank-badge'

export interface BankOption {
  id: string
  code: string
  name: string
}

/**
 * A bank dropdown that shows each bank's logo, in the list and on the closed field. A native
 * <select> can't show images, so this is a small listbox: arrow keys move, Enter or Space picks,
 * Escape or a click outside closes, and typing a letter jumps to a bank.
 */
export function BankSelect({
  id,
  banks,
  value,
  onChange,
  placeholder,
  disabled = false,
  invalid = false,
  unavailable,
}: {
  id: string
  banks: BankOption[]
  value: string
  onChange: (bankId: string) => void
  /** Shown when nothing is picked, e.g. "Choose the customer's bank" or "Loading banks…" */
  placeholder: string
  disabled?: boolean
  invalid?: boolean
  /** Why a bank can't be picked (e.g. "Didn't approve"), or null when it can */
  unavailable?: (bank: BankOption) => string | null
}) {
  const listId = useId()
  const [open, setOpen] = useState(false)
  const [active, setActive] = useState(-1)
  const root = useRef<HTMLDivElement>(null)
  const trigger = useRef<HTMLButtonElement>(null)
  const list = useRef<HTMLUListElement>(null)

  const selected = banks.find((b) => b.id === value) ?? null
  const reason = (b: BankOption) => unavailable?.(b) ?? null
  const pickable = (i: number) => {
    const b = banks[i]
    return b !== undefined && (reason(b) === null || b.id === value)
  }

  // Close on a click outside
  useEffect(() => {
    if (!open) return
    const onDown = (e: MouseEvent) => {
      if (!root.current?.contains(e.target as Node)) setOpen(false)
    }
    document.addEventListener('mousedown', onDown)
    return () => document.removeEventListener('mousedown', onDown)
  }, [open])

  // Keep the highlighted bank in view
  useEffect(() => {
    if (open && active >= 0) {
      const el = list.current?.querySelector<HTMLElement>(`[data-index="${active}"]`)
      // Not every environment has scrollIntoView (e.g. the test DOM)
      el?.scrollIntoView?.({ block: 'nearest' })
    }
  }, [open, active])

  const openList = () => {
    if (disabled || banks.length === 0) return
    const current = banks.findIndex((b) => b.id === value)
    setActive(current >= 0 ? current : banks.findIndex((_, i) => pickable(i)))
    setOpen(true)
  }
  const close = (focusTrigger = true) => {
    setOpen(false)
    if (focusTrigger) trigger.current?.focus()
  }
  const pick = (i: number) => {
    const b = banks[i]
    if (!b || !pickable(i)) return
    onChange(b.id)
    close()
  }
  const move = (from: number, step: 1 | -1) => {
    for (let i = from + step; i >= 0 && i < banks.length; i += step) {
      if (pickable(i)) return i
    }
    return from
  }
  const jumpTo = (letter: string) => {
    const start = active + 1
    for (let n = 0; n < banks.length; n++) {
      const i = (start + n) % banks.length
      if (pickable(i) && banks[i]?.name.toLowerCase().startsWith(letter)) return setActive(i)
    }
  }

  const onKeyDown = (e: KeyboardEvent) => {
    if (!open) {
      if (['ArrowDown', 'ArrowUp', 'Enter', ' '].includes(e.key)) {
        e.preventDefault()
        openList()
      }
      return
    }
    switch (e.key) {
      case 'ArrowDown':
        e.preventDefault()
        setActive((a) => move(a, 1))
        break
      case 'ArrowUp':
        e.preventDefault()
        setActive((a) => move(a, -1))
        break
      case 'Home':
        e.preventDefault()
        setActive(move(-1, 1))
        break
      case 'End':
        e.preventDefault()
        setActive(move(banks.length, -1))
        break
      case 'Enter':
      case ' ':
        e.preventDefault()
        pick(active)
        break
      case 'Escape':
        e.preventDefault()
        close()
        break
      case 'Tab':
        close(false)
        break
      default:
        if (e.key.length === 1 && /\S/.test(e.key)) jumpTo(e.key.toLowerCase())
    }
  }

  return (
    <div ref={root} className="relative">
      <button
        ref={trigger}
        id={id}
        type="button"
        role="combobox"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={listId}
        aria-activedescendant={open && active >= 0 ? `${listId}-${active}` : undefined}
        aria-invalid={invalid || undefined}
        disabled={disabled}
        onClick={() => (open ? close() : openList())}
        onKeyDown={onKeyDown}
        className={cn(
          fieldControl,
          'flex h-12 cursor-pointer items-center gap-3 pr-9 pl-1.5 text-left',
        )}
      >
        {selected ? (
          <>
            <BankBadge bank={selected} className="h-9 w-20 border border-border px-1.5 py-1" />
            <span className="truncate font-medium">{selected.name}</span>
          </>
        ) : (
          <span className="truncate pl-1.5 text-muted">{placeholder}</span>
        )}
        <ChevronDown
          aria-hidden
          className={cn(
            'pointer-events-none absolute top-1/2 right-3 size-4 -translate-y-1/2 text-muted transition-transform',
            open && 'rotate-180',
          )}
        />
      </button>

      {open && (
        <ul
          ref={list}
          id={listId}
          role="listbox"
          aria-labelledby={id}
          className="absolute z-30 mt-1 max-h-72 w-full overflow-y-auto rounded-lg border border-border bg-surface p-1 shadow-[0_8px_24px_rgb(20_25_42/0.12)]"
        >
          {banks.map((b, i) => {
            const why = reason(b)
            const isSelected = b.id === value
            const off = why !== null && !isSelected
            return (
              <li
                key={b.id}
                id={`${listId}-${i}`}
                data-index={i}
                role="option"
                aria-selected={isSelected}
                aria-disabled={off || undefined}
                onMouseEnter={() => !off && setActive(i)}
                onMouseDown={(e) => e.preventDefault()}
                onClick={() => pick(i)}
                className={cn(
                  'flex items-center gap-3 rounded-md px-2 py-1.5 text-sm',
                  off ? 'cursor-not-allowed opacity-50' : 'cursor-pointer',
                  i === active && !off && 'bg-accent',
                )}
              >
                <BankBadge bank={b} className="h-9 w-20 border border-border px-1.5 py-1" />
                <span className="min-w-0 flex-1">
                  <span className="block truncate font-medium">{b.name}</span>
                  {why && <span className="block text-xs text-muted">{why}</span>}
                </span>
                {isSelected && <Check aria-hidden className="size-4 shrink-0 text-primary" />}
              </li>
            )
          })}
        </ul>
      )}
    </div>
  )
}
