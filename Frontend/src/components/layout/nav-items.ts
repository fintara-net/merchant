import type { LinkProps } from '@tanstack/react-router'
import {
  ArrowLeftRight,
  BadgeCheck,
  Banknote,
  Boxes,
  Briefcase,
  Building2,
  ChartColumn,
  HandCoins,
  Landmark,
  // LayoutDashboard, (Overview, switched off)
  Package,
  ShieldCheck,
  Store,
  Tags,
  UserCog,
  Users,
  Wallet,
  type LucideIcon,
} from 'lucide-react'
import { PERMISSIONS, type Permission } from '@/features/permissions'
import type { UserType } from '@/features/users/schemas'

export interface NavItem {
  to: LinkProps['to'] & string
  label: string
  icon: LucideIcon
  permission: Permission
  /** Shown only to these kinds of user, on top of the permission */
  userTypes?: readonly UserType[]
  /**
   * Highlighted only on its own address, not on the pages under it. For an item whose address
   * is the start of another item's.
   */
  exact?: boolean
}

/** Menu items that fold under one heading */
export interface NavGroup {
  label: string
  icon: LucideIcon
  children: NavItem[]
  /** Stays a folding heading even when only one of its pages is allowed */
  alwaysFold?: boolean
}

export type NavEntry = NavItem | NavGroup

export const isNavGroup = (entry: NavEntry): entry is NavGroup => 'children' in entry

/** The fixed menu. The sidebar shows only the items the user has permission for. */
export const NAV_ENTRIES: NavEntry[] = [
  // Overview is switched off for now (see routes/_app/index.tsx)
  // { to: '/', label: 'Overview', icon: LayoutDashboard, permission: PERMISSIONS.DASHBOARD_VIEW },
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
    label: 'Digital Lending',
    icon: HandCoins,
    alwaysFold: true,
    children: [
      // Loans opens a new loan application straight away
      {
        to: '/digital-lending/loans/apply',
        label: 'OneBNPL EMI',
        icon: Banknote,
        permission: PERMISSIONS.LENDING_READ,
      },
      // Today, the last 30 days and every application
      {
        to: '/digital-lending/reports',
        label: 'Reports',
        icon: ChartColumn,
        permission: PERMISSIONS.LENDING_READ,
      },
      {
        to: '/digital-lending/settlements',
        label: 'Settlements',
        icon: Landmark,
        permission: PERMISSIONS.LENDING_READ,
      },
    ],
  },
  {
    label: 'Products',
    icon: Boxes,
    alwaysFold: true,
    children: [
      { to: '/products', label: 'Products', icon: Package, permission: PERMISSIONS.PRODUCTS_READ },
      {
        to: '/categories',
        label: 'Categories',
        icon: Tags,
        permission: PERMISSIONS.CATEGORIES_READ,
      },
      { to: '/brands', label: 'Brands', icon: BadgeCheck, permission: PERMISSIONS.BRANDS_READ },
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

/** Whether this user gets the menu item: the permission, and the user type when it's limited */
export function canSeeNavItem(
  item: NavItem,
  can: (permission: Permission) => boolean,
  userType: UserType,
) {
  return can(item.permission) && (!item.userTypes || item.userTypes.includes(userType))
}

/** Where to land after sign-in: the first page this user is allowed to open */
export function firstAllowedPath(granted: readonly string[]) {
  // Pages limited to some user types are never a landing page
  return NAV_ITEMS.find((item) => !item.userTypes && granted.includes(item.permission))?.to
}

/** Pages that are reached from the user menu rather than the sidebar */
const OTHER_PAGES: Record<string, string> = {
  '/two-factor': 'Two-factor authentication',
  '/forbidden': 'No access',
}

/** Sections whose pages aren't all in the menu: an open loan application belongs to Loans */
const SECTIONS: { prefix: string; label: string }[] = [
  { prefix: '/digital-lending/loans', label: 'OneBNPL EMI' },
]

/** Breadcrumb label for a path, e.g. /merchants → "Merchants". */
export function pageLabel(pathname: string) {
  const path = pathname.replace(/\/+$/, '') || '/'
  if (OTHER_PAGES[path]) return OTHER_PAGES[path]
  const section = SECTIONS.find((s) => path === s.prefix || path.startsWith(`${s.prefix}/`))
  if (section) return section.label
  const item = NAV_ITEMS.find((i) =>
    i.to === '/' ? path === '/' : path === i.to || path.startsWith(`${i.to}/`),
  )
  return item?.label ?? 'Page not found'
}
