import { Check, ChevronDown, Search } from 'lucide-react'
import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react'
import { cn } from '@/lib/utils'
import { BankBadge } from './bank-badge'

export interface BankOption {
  id: string
  code: string
  name: string
}

/**
 * A bank dropdown that shows each bank's logo, in the list and on the closed field, with a search
 * box (as in the OneBNPL LOS demo). A native <select> can't show images, so this is a small
 * listbox: type to filter, arrow keys move, Enter picks, Escape or a click outside closes.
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
  const [query, setQuery] = useState('')
  const [active, setActive] = useState(-1)
  const root = useRef<HTMLDivElement>(null)
  const trigger = useRef<HTMLButtonElement>(null)
  const search = useRef<HTMLInputElement>(null)
  const list = useRef<HTMLUListElement>(null)

  const selected = banks.find((b) => b.id === value) ?? null
  const q = query.trim().toLowerCase()
  const shown = q
    ? banks.filter((b) => b.name.toLowerCase().includes(q) || b.code.toLowerCase().includes(q))
    : banks
  const reason = (b: BankOption) => unavailable?.(b) ?? null
  const pickable = (i: number) => {
    const b = shown[i]
    return b !== undefined && (reason(b) === null || b.id === value)
  }
  const first = (from: number, step: 1 | -1) => {
    for (let i = from; i >= 0 && i < shown.length; i += step) if (pickable(i)) return i
    return -1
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

  // Typing goes straight to the search box
  useEffect(() => {
    if (open) search.current?.focus()
  }, [open])

  // Keep the highlighted bank in view
  useEffect(() => {
    if (!open || active < 0) return
    const el = list.current?.querySelector<HTMLElement>(`[data-index="${active}"]`)
    // Not every environment has scrollIntoView (e.g. the test DOM)
    el?.scrollIntoView?.({ block: 'nearest' })
  }, [open, active])

  const openList = () => {
    if (disabled || banks.length === 0) return
    setQuery('')
    const current = banks.findIndex((b) => b.id === value)
    setActive(current >= 0 ? current : banks.findIndex((b) => reason(b) === null))
    setOpen(true)
  }
  const close = (focusTrigger = true) => {
    setOpen(false)
    if (focusTrigger) trigger.current?.focus()
  }
  const pick = (i: number) => {
    const b = shown[i]
    if (!b || !pickable(i)) return
    onChange(b.id)
    close()
  }
  const move = (step: 1 | -1) =>
    setActive((a) => {
      const next = first(a + step, step)
      return next === -1 ? a : next
    })

  const onTriggerKeyDown = (e: KeyboardEvent) => {
    if (['ArrowDown', 'ArrowUp', 'Enter', ' '].includes(e.key)) {
      e.preventDefault()
      openList()
    }
  }
  const onSearchKeyDown = (e: KeyboardEvent) => {
    switch (e.key) {
      case 'ArrowDown':
        e.preventDefault()
        move(1)
        break
      case 'ArrowUp':
        e.preventDefault()
        move(-1)
        break
      case 'Enter':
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
    }
  }

  return (
    <div ref={root} className="relative">
      <button
        ref={trigger}
        id={id}
        type="button"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={listId}
        aria-invalid={invalid || undefined}
        disabled={disabled}
        onClick={() => (open ? close() : openList())}
        onKeyDown={onTriggerKeyDown}
        className={cn(
          'flex min-h-12 w-full cursor-pointer items-center gap-3 rounded-[10px] border border-[#cbd5e1] bg-surface px-3 py-1.5 text-left text-sm font-semibold text-foreground transition-[border-color,box-shadow] duration-150',
          'hover:border-primary-soft-border focus-visible:border-primary-bright focus-visible:ring-3 focus-visible:ring-[#e9e7ff] focus-visible:outline-none',
          open && 'border-primary-bright ring-3 ring-[#e9e7ff]',
          'disabled:cursor-not-allowed disabled:bg-surface-sunken disabled:text-muted aria-invalid:border-danger',
        )}
      >
        {selected ? (
          <>
            <BankBadge bank={selected} className="h-[34px] w-[76px] border border-border" />
            <span className="min-w-0 flex-1 truncate">{selected.name}</span>
          </>
        ) : (
          <span className="flex-1 truncate font-medium text-muted">{placeholder}</span>
        )}
        <ChevronDown
          aria-hidden
          className={cn(
            'size-4 shrink-0 text-muted transition-transform duration-150',
            open && 'rotate-180',
          )}
        />
      </button>

      {open && (
        <div className="pop-in absolute inset-x-0 top-[calc(100%+6px)] z-30 overflow-hidden rounded-xl border border-border bg-surface shadow-[0_14px_40px_rgb(15_23_42/0.16)]">
          <div className="flex items-center gap-2 border-b border-border px-3 py-2.5 text-muted">
            <Search aria-hidden className="size-4 shrink-0" />
            <input
              ref={search}
              value={query}
              onChange={(e) => {
                setQuery(e.target.value)
                setActive(0)
              }}
              onKeyDown={onSearchKeyDown}
              placeholder="Search banks"
              aria-label="Search banks"
              aria-controls={listId}
              aria-activedescendant={active >= 0 ? `${listId}-${active}` : undefined}
              autoComplete="off"
              className="min-w-0 flex-1 bg-transparent py-1 text-sm font-medium text-foreground outline-none placeholder:text-muted"
            />
          </div>
          <ul
            ref={list}
            id={listId}
            role="listbox"
            aria-labelledby={id}
            className="max-h-80 overflow-y-auto p-1.5"
          >
            {shown.length === 0 && (
              <li className="px-2 py-2 text-sm font-medium text-muted">No banks match.</li>
            )}
            {shown.map((b, i) => {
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
                    'flex items-center gap-3 rounded-lg px-2 py-[7px] text-[13.5px] font-semibold transition-colors duration-100',
                    off ? 'cursor-not-allowed opacity-45' : 'cursor-pointer',
                    isSelected
                      ? 'bg-[#e9e7ff] text-primary-hover'
                      : i === active && !off && 'bg-primary-soft',
                  )}
                >
                  <BankBadge
                    bank={b}
                    className="h-[26px] w-[58px] rounded-md border border-border px-1 py-0.5"
                  />
                  <span className="min-w-0 flex-1">
                    <span className="block truncate">{b.name}</span>
                    {why && <span className="block text-xs font-medium text-muted">{why}</span>}
                  </span>
                  {isSelected && <Check aria-hidden className="size-4 shrink-0" />}
                </li>
              )
            })}
          </ul>
        </div>
      )}
    </div>
  )
}
