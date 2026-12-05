import { useSuspenseQuery } from '@tanstack/react-query'
import { Link, useRouterState } from '@tanstack/react-router'
import { ChevronDown, X } from 'lucide-react'
import { useEffect, useState } from 'react'
import fintaraLogo from '@/assets/brand/fintara-logo.png'
import { Logo } from '@/components/brand/logo'
import { BRAND } from '@/config/brand'
import { sessionQueryOptions } from '@/features/auth/api'
import { usePermissions } from '@/features/permissions'
import { cn } from '@/lib/utils'
import { useUiStore } from '@/stores/ui-store'
import {
  canSeeNavItem,
  isNavGroup,
  NAV_ENTRIES,
  pageLabel,
  type NavEntry,
  type NavGroup,
  type NavItem,
} from './nav-items'

const MENU_ITEMS = NAV_ENTRIES.flatMap((entry) => (isNavGroup(entry) ? entry.children : [entry]))

/**
 * A page no menu item leads to, that the breadcrumb still files under this item: an open loan
 * application belongs to Loans.
 */
function belongsTo(pathname: string, item: NavItem) {
  const path = pathname.replace(/\/+$/, '') || '/'
  const inMenu = MENU_ITEMS.some((i) =>
    i.to === '/' ? path === '/' : path === i.to || path.startsWith(`${i.to}/`),
  )
  return !inMenu && pageLabel(path) === item.label
}

function SidebarLink({ item, nested = false }: { item: NavItem; nested?: boolean }) {
  const collapsed = useUiStore((s) => s.sidebarCollapsed)
  const setMobileOpen = useUiStore((s) => s.setMobileNavOpen)
  const pathname = useRouterState({ select: (s) => s.location.pathname })
  const { to, label, icon: Icon } = item
  return (
    <Link
      to={to}
      title={collapsed ? label : undefined}
      onClick={() => setMobileOpen(false)}
      // Overview, and items marked exact, light up only on their own page
      activeOptions={{ exact: to === '/' || item.exact === true }}
      // Also lit on the pages it owns that aren't in the menu
      inactiveProps={belongsTo(pathname, item) ? { 'data-status': 'active' } : undefined}
      className={cn(
        'group flex h-10 items-center gap-3 rounded-md px-3 text-sm font-medium text-muted transition-colors',
        'hover:bg-accent hover:text-foreground',
        'data-[status=active]:bg-brand-gradient data-[status=active]:font-semibold data-[status=active]:text-white data-[status=active]:shadow-[inset_3px_0_0_var(--gold)]',
        nested && 'pl-6',
        collapsed && 'lg:justify-center lg:px-0',
      )}
    >
      <Icon aria-hidden className="size-4.5 shrink-0 group-data-[status=active]:text-white" />
      <span className={cn(collapsed && 'lg:sr-only')}>{label}</span>
    </Link>
  )
}

/** A heading that folds its pages. On the icon-only rail the pages show directly. */
function SidebarGroup({ group }: { group: NavGroup }) {
  const collapsed = useUiStore((s) => s.sidebarCollapsed)
  const pathname = useRouterState({ select: (s) => s.location.pathname })
  const hasCurrentPage = group.children.some(
    (child) => pathname.startsWith(child.to) || belongsTo(pathname, child),
  )
  // Stays open on the current page until the user folds it themselves
  const [toggled, setToggled] = useState<boolean | null>(null)
  const open = toggled ?? hasCurrentPage
  const { label, icon: Icon } = group

  return (
    <div className="flex flex-col gap-0.5">
      <button
        type="button"
        aria-expanded={open}
        onClick={() => setToggled(!open)}
        className={cn(
          'flex h-10 w-full items-center gap-3 rounded-md px-3 text-sm font-medium text-muted transition-colors',
          'hover:bg-accent hover:text-foreground',
          collapsed && 'lg:hidden',
        )}
      >
        <Icon aria-hidden className="size-4.5 shrink-0" />
        <span className="flex-1 text-left">{label}</span>
        <ChevronDown
          aria-hidden
          className={cn('size-4 shrink-0 transition-transform', open && 'rotate-180')}
        />
      </button>
      <div className={cn('flex-col gap-0.5', open ? 'flex' : 'hidden', collapsed && 'lg:flex')}>
        {group.children.map((child) => (
          <SidebarLink key={child.to} item={child} nested={!collapsed} />
        ))}
      </div>
    </div>
  )
}

/**
 * Statement sidebar. The menu is a fixed list filtered by the user's permissions;
 * the current page is tinted purple and its icon turns gold.
 */
export function Sidebar() {
  const collapsed = useUiStore((s) => s.sidebarCollapsed)
  const mobileOpen = useUiStore((s) => s.mobileNavOpen)
  const setMobileOpen = useUiStore((s) => s.setMobileNavOpen)
  const { can } = usePermissions()
  const { data: user } = useSuspenseQuery(sessionQueryOptions)
  const allowed = (item: NavItem) => canSeeNavItem(item, can, user.userType)
  // A group with one allowed page shows just that page, unless it always folds
  const entries = NAV_ENTRIES.flatMap((entry): NavEntry[] => {
    if (!isNavGroup(entry)) return allowed(entry) ? [entry] : []
    const children = entry.children.filter(allowed)
    if (children.length > 1 || (entry.alwaysFold && children.length === 1)) {
      return [{ ...entry, children }]
    }
    return children
  })

  // Escape closes the phone drawer
  useEffect(() => {
    if (!mobileOpen) return
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && setMobileOpen(false)
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [mobileOpen, setMobileOpen])

  return (
    <>
      <aside
        className={cn(
          'fixed inset-y-0 left-0 z-40 flex w-64 flex-col border-r border-border bg-surface transition-[width,translate] duration-200',
          'lg:sticky lg:top-0 lg:h-dvh lg:w-60 lg:translate-x-0',
          mobileOpen ? 'translate-x-0' : '-translate-x-full',
          collapsed && 'lg:w-16',
        )}
      >
        <div
          className={cn(
            'flex h-14 shrink-0 items-center justify-between border-b border-border px-5',
            collapsed && 'lg:justify-center lg:px-0',
          )}
        >
          {/* On wide screens the logo fills the header, with the same space on both sides */}
          <Link
            to="/"
            onClick={() => setMobileOpen(false)}
            className={cn('rounded-sm', !collapsed && 'lg:w-full')}
          >
            <Logo className={cn(collapsed ? 'lg:hidden' : 'lg:h-auto lg:w-full')} />
            {collapsed && <Logo compact className="hidden lg:block" />}
          </Link>
          <button
            type="button"
            onClick={() => setMobileOpen(false)}
            aria-label="Close menu"
            className="grid size-8 place-items-center rounded-md text-muted hover:bg-accent hover:text-foreground lg:hidden"
          >
            <X className="size-4" />
          </button>
        </div>

        <nav aria-label="Main" className="flex flex-1 flex-col gap-0.5 overflow-y-auto p-2.5">
          {entries.map((entry) =>
            isNavGroup(entry) ? (
              <SidebarGroup key={entry.label} group={entry} />
            ) : (
              <SidebarLink key={entry.to} item={entry} />
            ),
          )}
        </nav>

        <p
          className={cn(
            'flex shrink-0 items-center gap-2 border-t border-border px-5 py-3 text-sm font-medium text-muted',
            collapsed && 'lg:hidden',
          )}
        >
          Powered by
          <img src={fintaraLogo} alt={BRAND.poweredBy} className="h-5 w-auto" />
        </p>
      </aside>

      {mobileOpen && (
        <div
          aria-hidden
          className="fixed inset-0 z-30 bg-[rgb(20_25_42/0.45)] lg:hidden"
          onClick={() => setMobileOpen(false)}
        />
      )}
    </>
  )
}
