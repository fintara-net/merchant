import { useQuery } from '@tanstack/react-query'
import { LockKeyhole, Nfc } from 'lucide-react'
import type { ReactNode } from 'react'
import logoOnDark from '@/assets/brand/onebnpl-plus-logo-light.png'
import { Logo } from '@/components/brand/logo'
import { BRAND } from '@/config/brand'
import { publicConfigQueryOptions } from '@/features/auth/two-factor'
import { cn } from '@/lib/utils'

interface AuthLayoutProps {
  children: ReactNode
  /** Under the form, e.g. a sign-out or back link */
  footer?: ReactNode
  /** Wider column for content like the 2FA setup steps */
  wide?: boolean
}

/**
 * Shared frame for sign-in and the security steps: the violet promo panel with the OneBNPL Plus
 * card on desktop (hidden on phones) and the form on white, with the logo above it.
 */
export function AuthLayout({ children, footer, wide = false }: AuthLayoutProps) {
  return (
    <div className="flex min-h-dvh flex-col bg-surface lg:grid lg:grid-cols-[minmax(0,6fr)_minmax(0,7fr)]">
      <PromoPanel />

      <main className="flex flex-1 flex-col px-5 py-10 sm:px-10">
        <div className="flex flex-1 items-center justify-center">
          <div className={cn('w-full', wide ? 'max-w-lg' : 'max-w-[26rem]')}>
            <Logo large className="mb-10" />
            {children}
          </div>
        </div>
        {footer && (
          <div
            className={cn(
              'mx-auto mt-8 w-full text-sm text-muted',
              wide ? 'max-w-lg' : 'max-w-[26rem]',
            )}
          >
            {footer}
          </div>
        )}
        <p
          className={cn(
            'mx-auto mt-6 w-full text-xs text-muted lg:hidden',
            wide ? 'max-w-lg' : 'max-w-[26rem]',
          )}
        >
          Powered by {BRAND.poweredBy}
        </p>
      </main>
    </div>
  )
}

/** Title block for auth screens. `step` shows where the user is in a multi-step flow. */
export function AuthHeading({
  title,
  description,
  step,
}: {
  title: string
  description?: ReactNode
  step?: string
}) {
  return (
    <div className="mb-7">
      {step && <p className="mb-2 text-sm font-medium text-muted">{step}</p>}
      <h1 className="text-2xl font-semibold text-balance">{title}</h1>
      {description && <p className="mt-1.5 text-sm text-muted">{description}</p>}
    </div>
  )
}

/** The left column: the headline, the security note and a tilted OneBNPL Plus card */
function PromoPanel() {
  // The note only says what this server really asks for
  const { data: config } = useQuery(publicConfigQueryOptions)

  return (
    <aside className="relative hidden overflow-hidden bg-[linear-gradient(160deg,#7c48d8_0%,#5a2bc0_38%,#3d1a9e_72%,#2e1285_100%)] px-[clamp(2.5rem,5vw,7rem)] pt-[clamp(4rem,12vh,8rem)] pb-10 text-white lg:flex lg:flex-col">
      {/* Soft light from the top left, like the card is lit */}
      <div
        aria-hidden
        className="pointer-events-none absolute -top-40 -left-40 size-[36rem] rounded-full bg-white/10 blur-3xl"
      />

      <div className="relative">
        <h2 className="text-[clamp(2.25rem,3.4vw,3.25rem)] leading-[1.12] font-bold tracking-tight">
          Your Dreams,
          <br />
          Now Within Reach.
        </h2>

        {config?.twoFactorEnabled && (
          <p className="mt-9 flex max-w-xs items-start gap-3 text-sm leading-relaxed text-white/90">
            <LockKeyhole aria-hidden className="mt-0.5 size-4.5 shrink-0" />
            Changes are confirmed with a code from an authenticator app.
          </p>
        )}
      </div>

      <div className="relative flex flex-1 items-center justify-center py-10">
        <PlusCard />
      </div>

      <p className="relative border-t border-white/20 pt-5 text-sm text-white/90">
        {BRAND.productName}, powered by {BRAND.poweredBy}. © {new Date().getFullYear()}
      </p>
    </aside>
  )
}

/** A OneBNPL Plus card drawn in CSS, tilted in 3D */
function PlusCard() {
  return (
    <div aria-hidden className="w-[min(26rem,80%)] [perspective:1400px]">
      <div className="relative aspect-[1.586] [transform:rotateX(16deg)_rotateY(-8deg)_rotateZ(-14deg)] rounded-[1.4rem] border border-white/20 bg-[linear-gradient(150deg,#5b34b8_0%,#3f1f97_55%,#311680_100%)] shadow-[0_40px_60px_-20px_rgba(20,5,60,0.7),inset_0_1px_0_rgba(255,255,255,0.18)]">
        <img src={logoOnDark} alt="" className="absolute top-[18%] left-[9%] h-[9%] w-auto" />
        <Nfc className="absolute top-[13%] right-[9%] size-[10%] text-white/90" strokeWidth={2} />
        <CardChip className="absolute top-[45%] left-[10%] h-[17%] w-auto" />
      </div>
    </div>
  )
}

function CardChip({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 52 40" className={className}>
      <defs>
        <linearGradient id="card-chip" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor="#f3dca0" />
          <stop offset="1" stopColor="#c9a55a" />
        </linearGradient>
      </defs>
      <rect width="52" height="40" rx="7" fill="url(#card-chip)" />
      <path
        d="M0 14h16M0 26h16M36 14h16M36 26h16M16 0v40M36 0v40M16 20h20"
        stroke="#a8823a"
        strokeWidth="1.4"
        fill="none"
        opacity="0.75"
      />
    </svg>
  )
}
