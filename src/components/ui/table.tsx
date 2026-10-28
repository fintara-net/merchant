import type { ComponentProps } from 'react'
import { cn } from '@/lib/utils'

export function Table({ className, ...props }: ComponentProps<'table'>) {
  return (
    <div className="overflow-x-auto">
      <table className={cn('w-full text-left text-sm', className)} {...props} />
    </div>
  )
}
export const THead = (p: ComponentProps<'thead'>) => (
  <thead
    {...p}
    className={cn('border-b bg-accent/60 text-xs tracking-wide text-muted uppercase', p.className)}
  />
)
export const TBody = (p: ComponentProps<'tbody'>) => (
  <tbody
    {...p}
    className={cn('divide-y [&>tr]:transition-colors [&>tr:hover]:bg-accent/50', p.className)}
  />
)
export const Th = (p: ComponentProps<'th'>) => (
  <th {...p} className={cn('px-4 py-3 font-semibold', p.className)} />
)
export const Td = (p: ComponentProps<'td'>) => (
  <td {...p} className={cn('px-4 py-3 whitespace-nowrap', p.className)} />
)
