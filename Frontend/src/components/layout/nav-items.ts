import type { LinkProps } from '@tanstack/react-router'
import {
  ArrowLeftRight,
  Briefcase,
  Building2,
  Landmark,
  LayoutDashboard,
  ShieldCheck,
  Store,
  UserCog,
  Users,
  Wallet,
  type LucideIcon,
} from 'lucide-react'
import { PERMISSIONS, type Permission } from '@/features/permissions'

export interface NavItem {
  to: LinkProps['to'] & string
  label: string
  icon: LucideIcon
  permission: Permission
}

/** Menu items that fold under one heading */
export interface NavGroup {
  label: string
  icon: LucideIcon
  children: NavItem[]
}

export type NavEntry = NavItem | NavGroup

export const isNavGroup = (entry: NavEntry): entry is NavGroup => 'children' in entry

/** The fixed menu. The sidebar shows only the items the user has permission for. */
export const NAV_ENTRIES: NavEntry[] = [
  { to: '/', label: 'Overview', icon: LayoutDashboard, permission: PERMISSIONS.DASHBOARD_VIEW },
  {
    label: 'Payments',
    icon: Wallet,
    children: [
      {
        to: '/transactions',
        label: 'Transactions',
        icon: ArrowLeftRight,
        permission: PERMISSIONS.TRANSACTIONS_READ,
      },
      {
        to: '/settlements',
        label: 'Settlements',
        icon: Landmark,
        permission: PERMISSIONS.TRANSACTIONS_READ,
      },
    ],
  },
  {
    label: 'Organisations',
    icon: Briefcase,
    children: [
      {
        to: '/issuing-banks',
        label: 'Issuing banks',
        icon: Building2,
        permission: PERMISSIONS.ISSUING_BANKS_READ,
      },
      { to: '/merchants', label: 'Merchants', icon: Store, permission: PERMISSIONS.MERCHANTS_READ },
    ],
  },
  {
    label: 'User management',
    icon: UserCog,
    children: [
      { to: '/users', label: 'Users', icon: Users, permission: PERMISSIONS.USERS_READ },
      { to: '/roles', label: 'Roles', icon: ShieldCheck, permission: PERMISSIONS.ROLES_READ },
    ],
  },
]

const NAV_ITEMS = NAV_ENTRIES.flatMap((entry) => (isNavGroup(entry) ? entry.children : [entry]))

/** Where to land after sign-in: the first page this user is allowed to open */
export function firstAllowedPath(granted: readonly string[]) {
  return NAV_ITEMS.find((item) => granted.includes(item.permission))?.to
}

/** Pages that are reached from the user menu rather than the sidebar */
const OTHER_PAGES: Record<string, string> = {
  '/two-factor': 'Two-factor authentication',
  '/forbidden': 'No access',
}

/** Breadcrumb label for a path, e.g. /merchants → "Merchants". */
export function pageLabel(pathname: string) {
  const path = pathname.replace(/\/+$/, '') || '/'
  if (OTHER_PAGES[path]) return OTHER_PAGES[path]
  const item = NAV_ITEMS.find((i) =>
    i.to === '/' ? path === '/' : path === i.to || path.startsWith(`${i.to}/`),
  )
  return item?.label ?? 'Page not found'
}
