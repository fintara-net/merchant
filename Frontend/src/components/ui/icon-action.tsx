import type { LucideIcon } from 'lucide-react'
import { Button } from './button'

/** A small icon button for a table row's actions; a disabled one still explains itself on hover */
export function IconAction({
  label,
  icon: Icon,
  onClick,
  danger = false,
  disabled = false,
}: {
  label: string
  icon: LucideIcon
  onClick: () => void
  danger?: boolean
  disabled?: boolean
}) {
  const button = (
    <Button
      variant="ghost"
      size="icon-sm"
      aria-label={label}
      title={disabled ? undefined : label}
      disabled={disabled}
      onClick={onClick}
      className={danger ? 'text-danger hover:bg-danger-soft' : 'text-muted hover:text-primary'}
    >
      <Icon aria-hidden />
    </Button>
  )
  return disabled ? <span title={label}>{button}</span> : button
}
