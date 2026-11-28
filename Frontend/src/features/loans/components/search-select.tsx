import { Check, ChevronDown, Search } from 'lucide-react'
import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import { cn } from '@/lib/utils'

export interface SearchOption {
  /** '' for an "All …" option */
  value: string
  label: string
  /** A second line, e.g. "Mobile phones · Model A56" */
  sub?: string
  /** On the right, e.g. the MRP or a count */
  aside?: ReactNode
  /** What typing matches (defaults to the label) */
  search?: string
  /** A small picture on the left, e.g. the product's icon */
  thumb?: ReactNode
}

/**
 * A dropdown with a search box, as in the OneBNPL LOS demo: type to filter (matches that start
 * with the text come first), arrow keys move, Enter picks, Escape or a click outside closes.
 * Typing a letter on the closed field opens it with that letter searched.
 */
export function SearchSelect({
  id,
  options,
  value,
  onChange,
  placeholder,
  searchPlaceholder,
  emptyText = 'Nothing matches.',
  disabled = false,
  invalid = false,
  label,
}: {
  id: string
  options: SearchOption[]
  value: string
  onChange: (value: string) => void
  /** Shown when nothing is picked */
  placeholder?: string
  /** e.g. "Search products, brands or models" */
  searchPlaceholder: string
  emptyText?: string
  disabled?: boolean
  invalid?: boolean
  /** For screen readers when there's no visible <label for={id}> */
  label?: string
}) {
  const listId = useId()
  const [open, setOpen] = useState(false)
  const [query, setQuery] = useState('')
  const [active, setActive] = useState(0)
  const root = useRef<HTMLDivElement>(null)
  const trigger = useRef<HTMLButtonElement>(null)
  const search = useRef<HTMLInputElement>(null)
  const list = useRef<HTMLUListElement>(null)

  const selected = options.find((o) => o.value === value) ?? null
  const q = query.trim().toLowerCase()
  const matching = q
    ? options.filter((o) => (o.search ?? o.label).toLowerCase().includes(q))
    : options
  // Labels that start with what was typed come first
  const shown = q
    ? [
        ...matching.filter((o) => o.label.toLowerCase().startsWith(q)),
        ...matching.filter((o) => !o.label.toLowerCase().startsWith(q)),
      ]
    : matching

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

  // Keep the highlighted option in view (not every environment has scrollIntoView)
  useEffect(() => {
    if (!open) return
    list.current
      ?.querySelector<HTMLElement>(`[data-index="${active}"]`)
      ?.scrollIntoView?.({ block: 'nearest' })
  }, [open, active])

  const openList = (startWith = '') => {
    if (disabled) return
    setQuery(startWith)
    setActive(
      startWith
        ? 0
        : Math.max(
            0,
            options.findIndex((o) => o.value === value),
          ),
    )
    setOpen(true)
  }
  const close = (focusTrigger = true) => {
    setOpen(false)
    if (focusTrigger) trigger.current?.focus()
  }
  const pick = (i: number) => {
    const o = shown[i]
    if (!o) return
    onChange(o.value)
    close()
  }
  const move = (step: 1 | -1) => setActive((a) => Math.max(0, Math.min(shown.length - 1, a + step)))

  const onTriggerKeyDown = (e: KeyboardEvent) => {
    if (['ArrowDown', 'ArrowUp', 'Enter', ' '].includes(e.key)) {
      e.preventDefault()
      openList()
    } else if (e.key.length === 1 && !e.ctrlKey && !e.metaKey && !e.altKey) {
      e.preventDefault()
      openList(e.key)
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
    <div ref={root} className="relative min-w-0">
      <button
        ref={trigger}
        id={id}
        type="button"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={listId}
        aria-invalid={invalid || undefined}
        aria-label={label}
        disabled={disabled}
        onClick={() => (open ? close() : openList())}
        onKeyDown={onTriggerKeyDown}
        className={cn(
          'flex min-h-10 w-full cursor-pointer items-center gap-2.5 rounded-[10px] border border-[#cbd5e1] bg-surface px-3 py-1.5 text-left text-sm font-medium text-foreground transition-[border-color,box-shadow] duration-150',
          'hover:border-primary-soft-border focus-visible:border-primary-bright focus-visible:ring-3 focus-visible:ring-[#e9e7ff] focus-visible:outline-none',
          open && 'border-primary-bright ring-3 ring-[#e9e7ff]',
          'disabled:cursor-not-allowed disabled:bg-surface-sunken disabled:text-muted aria-invalid:border-danger',
        )}
      >
        {selected?.thumb && <span className="shrink-0">{selected.thumb}</span>}
        <span className={cn('min-w-0 flex-1 truncate', !selected && 'text-muted')}>
          {selected ? selected.label : placeholder}
        </span>
        {selected?.aside && (
          <span className="shrink-0 text-xs font-semibold text-muted tabular-nums">
            {selected.aside}
          </span>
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
        <div className="pop-in absolute inset-x-0 top-[calc(100%+6px)] z-30 min-w-64 overflow-hidden rounded-xl border border-border bg-surface shadow-[0_14px_40px_rgb(15_23_42/0.16)]">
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
              placeholder={searchPlaceholder}
              aria-label={searchPlaceholder}
              aria-controls={listId}
              aria-activedescendant={shown[active] ? `${listId}-${active}` : undefined}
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
              <li className="px-2 py-2 text-sm font-medium text-muted">{emptyText}</li>
            )}
            {shown.map((o, i) => {
              const isSelected = o.value === value
              return (
                <li
                  key={o.value || '_all'}
                  id={`${listId}-${i}`}
                  data-index={i}
                  role="option"
                  aria-selected={isSelected}
                  onMouseEnter={() => setActive(i)}
                  onMouseDown={(e) => e.preventDefault()}
                  onClick={() => pick(i)}
                  className={cn(
                    'flex cursor-pointer items-center gap-3 rounded-lg px-2 py-[7px] text-[13.5px] font-semibold transition-colors duration-100',
                    isSelected
                      ? 'bg-[#e9e7ff] text-primary-hover'
                      : i === active && 'bg-primary-soft',
                  )}
                >
                  {o.thumb && <span className="shrink-0">{o.thumb}</span>}
                  <span className="min-w-0 flex-1">
                    <span className="block truncate">{o.label}</span>
                    {o.sub && (
                      <span className="block truncate text-xs font-medium text-muted">{o.sub}</span>
                    )}
                  </span>
                  {o.aside && (
                    <span className="shrink-0 text-xs font-semibold text-muted tabular-nums">
                      {o.aside}
                    </span>
                  )}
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
