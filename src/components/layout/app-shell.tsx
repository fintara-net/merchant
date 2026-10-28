import { useMutation, useQueryClient, useSuspenseQuery } from '@tanstack/react-query'
import { Link, Outlet, useRouter } from '@tanstack/react-router'
import { LogOut, Menu, X } from 'lucide-react'
import { useState } from 'react'
import { Logo } from '@/components/brand/logo'
import { BrandWave } from '@/components/brand/wave'
import { Button } from '@/components/ui/button'
import { BRAND } from '@/config/brand'
import { logout, sessionQueryOptions } from '@/features/auth/api'
import { usePermissions } from '@/features/permissions'
import { cn } from '@/lib/utils'
import { NAV_ITEMS } from './nav-items'

export function AppShell() {
  const [open, setOpen] = useState(false)
  const { data: user } = useSuspenseQuery(sessionQueryOptions)
  const { can } = usePermissions()
  const queryClient = useQueryClient()
  const router = useRouter()

  const logoutMutation = useMutation({
    mutationFn: logout,
    onSettled: async () => {
      queryClient.clear()
      await router.navigate({ to: '/login' })
    },
  })

  const items = NAV_ITEMS.filter((item) => can(item.permission))
  const initials = user.name
    .split(' ')
    .map((part) => part[0])
    .join('')
    .slice(0, 2)
    .toUpperCase()

  return (
    <div className="flex min-h-dvh">
      {/* Sidebar — brand black, matching the login panel */}
      <aside
        className={cn(
          'fixed inset-y-0 left-0 z-40 flex w-68 flex-col overflow-hidden bg-brand-black text-white transition-transform lg:sticky lg:top-0 lg:h-dvh lg:translate-x-0',
          open ? 'translate-x-0' : '-translate-x-full',
        )}
      >
        <BrandWave className="absolute inset-x-0 bottom-0 h-80 w-full opacity-50" />

        <div className="relative flex h-18 items-center justify-between px-6">
          <Logo className="text-lg" />
          <Button
            variant="ghost"
            size="icon"
            className="text-white/70 hover:bg-white/10 hover:text-white lg:hidden"
            onClick={() => setOpen(false)}
          >
            <X className="size-4" />
            <span className="sr-only">Close menu</span>
          </Button>
        </div>

        <p className="relative px-6 pt-4 pb-2 text-[11px] font-semibold tracking-[0.2em] text-white/40 uppercase">
          Menu
        </p>
        <nav className="relative flex flex-1 flex-col gap-1 px-3">
          {items.map(({ to, label, icon: Icon }) => (
            <Link
              key={label}
              to={to}
              onClick={() => setOpen(false)}
              activeOptions={{ exact: to === '/' }}
              className="group flex items-center gap-3 rounded-xl px-3 py-2.5 text-sm font-medium text-white/65 transition-colors hover:bg-white/8 hover:text-white data-[status=active]:bg-brand-600 data-[status=active]:text-white data-[status=active]:shadow-lg data-[status=active]:shadow-brand-600/30"
            >
              <Icon className="size-4 text-brand-400 group-data-[status=active]:text-white" />
              {label}
            </Link>
          ))}
        </nav>

        <div className="relative m-3 rounded-2xl bg-white/6 p-3 ring-1 ring-white/10 backdrop-blur-sm">
          <div className="flex items-center gap-3">
            <span className="grid size-9 shrink-0 place-items-center rounded-full bg-linear-to-br from-brand-400 to-brand-600 text-xs font-bold">
              {initials}
            </span>
            <div className="min-w-0">
              <p className="truncate text-sm font-semibold">{user.name}</p>
              <p className="truncate text-xs text-white/55">{user.email}</p>
            </div>
          </div>
          <button
            type="button"
            disabled={logoutMutation.isPending}
            onClick={() => logoutMutation.mutate()}
            className="mt-3 flex w-full items-center justify-center gap-2 rounded-lg border border-white/15 py-2 text-xs font-semibold text-white/80 transition-colors hover:bg-white/10 hover:text-white focus-visible:outline-2 focus-visible:outline-brand-400 disabled:opacity-50"
          >
            <LogOut className="size-3.5" /> Sign out
          </button>
        </div>
      </aside>

      {open && (
        <div
          className="fixed inset-0 z-30 bg-black/60 backdrop-blur-sm lg:hidden"
          onClick={() => setOpen(false)}
        />
      )}

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-20 flex h-16 items-center gap-3 bg-brand-black px-4 text-white lg:hidden">
          <Button
            variant="ghost"
            size="icon"
            className="text-white hover:bg-white/10 hover:text-white"
            onClick={() => setOpen(true)}
          >
            <Menu className="size-5" />
            <span className="sr-only">Open menu</span>
          </Button>
          <Logo className="text-base" />
        </header>
        <main className="mx-auto w-full max-w-7xl flex-1 p-4 sm:p-6 lg:p-10">
          <Outlet />
        </main>
        <footer className="px-4 pb-6 text-center text-xs text-muted sm:px-6 lg:px-10">
          Powered by <span className="font-semibold text-foreground">{BRAND.poweredBy}</span>
        </footer>
      </div>
    </div>
  )
}
