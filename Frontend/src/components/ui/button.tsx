import { cva, type VariantProps } from 'class-variance-authority'
import { LoaderCircle } from 'lucide-react'
import type { ComponentProps } from 'react'
import { cn } from '@/lib/utils'

export const buttonVariants = cva(
  'inline-flex shrink-0 items-center justify-center gap-2 rounded-lg text-sm font-semibold whitespace-nowrap transition-colors disabled:pointer-events-none disabled:opacity-50 [&_svg]:size-4 [&_svg]:shrink-0',
  {
    variants: {
      variant: {
        primary:
          'bg-brand-gradient-strong text-primary-foreground shadow-[var(--primary-glow)] hover:brightness-110 active:brightness-95',
        /** On the violet band: white button, purple text */
        inverse: 'bg-surface text-primary hover:bg-primary-soft active:bg-primary-soft-border',
        outline:
          'border border-border bg-surface text-foreground hover:border-[#c3cad5] hover:bg-accent active:bg-[#e3e8ef]',
        ghost: 'text-foreground hover:bg-accent active:bg-[#e3e8ef]',
        danger: 'bg-danger text-white hover:bg-[#9a3020] active:bg-[#86291b]',
        /** Destructive action that should not shout: red text on a plain button */
        'danger-outline':
          'border border-border bg-surface text-danger hover:border-danger/40 hover:bg-danger-soft',
      },
      size: {
        sm: 'h-8 px-3',
        md: 'h-9 px-4',
        /** The page's main action, e.g. Submit details */
        lg: 'h-11 px-6 text-base [&_svg]:size-[18px]',
        icon: 'size-9',
        'icon-sm': 'size-8',
      },
    },
    defaultVariants: { variant: 'primary', size: 'md' },
  },
)

interface ButtonProps extends ComponentProps<'button'>, VariantProps<typeof buttonVariants> {
  /** Shows a spinner and blocks clicks while a request is running */
  loading?: boolean
}

export function Button({
  className,
  variant,
  size,
  type = 'button',
  loading = false,
  disabled,
  children,
  ...props
}: ButtonProps) {
  return (
    <button
      type={type}
      disabled={disabled || loading}
      aria-busy={loading || undefined}
      className={cn(buttonVariants({ variant, size }), className)}
      {...props}
    >
      {loading && <LoaderCircle className="animate-spin" aria-hidden />}
      {children}
    </button>
  )
}
