import { z } from 'zod'

export const permissionAreaSchema = z.object({
  code: z.string(),
  name: z.string(),
  /** False for areas that show every organisation's data */
  allowedForMerchants: z.boolean(),
  actions: z.array(z.object({ key: z.string(), label: z.string() })),
  /** The actions the Bank role may hold here; empty when bank users can't use the area */
  bankActions: z.array(z.string()),
})
export type PermissionArea = z.infer<typeof permissionAreaSchema>

/** Ticked actions per area, e.g. { transactions: ['read', 'export'] } */
export type RolePermissions = Record<string, string[]>

export const ROLE_AUDIENCE_LABELS = {
  fintara: 'Fintara',
  bank: 'Banks',
  merchant: 'Merchants',
} as const

export const roleSchema = z.object({
  id: z.string(),
  code: z.string(),
  name: z.string(),
  description: z.string().nullable(),
  appliesTo: z.enum(['fintara', 'bank', 'merchant']),
  /** Can't be deleted (seeding looks it up). Never shown as a label, and never stops editing */
  isBuiltIn: z.boolean(),
  isActive: z.boolean(),
  userCount: z.number().int(),
  permissions: z.record(z.string(), z.array(z.string())),
})
export type Role = z.infer<typeof roleSchema>

export const roleFormSchema = z.object({
  name: z.string().trim().min(2, 'Role name is required').max(100, 'Use at most 100 characters'),
  description: z.string().trim().max(300, 'Use at most 300 characters'),
  permissions: z
    .record(z.string(), z.array(z.string()))
    .refine((p) => Object.values(p).some((actions) => actions.length > 0), {
      message: 'Select at least one permission',
    }),
})
export type RoleFormInput = z.input<typeof roleFormSchema>
export type RoleFormValues = z.output<typeof roleFormSchema>

const READ = 'read'

/** Keeps the area's actions in catalogue order, and drops the area when nothing is ticked */
function withActions(
  permissions: RolePermissions,
  area: PermissionArea,
  actions: ReadonlySet<string>,
): RolePermissions {
  const next = { ...permissions }
  const ordered = area.actions.map((a) => a.key).filter((key) => actions.has(key))
  if (ordered.length > 0) next[area.code] = ordered
  else delete next[area.code]
  return next
}

/**
 * Ticks or unticks one action. Every action needs View, so ticking any action also ticks
 * View, and unticking View clears the whole area.
 */
export function toggleAction(
  permissions: RolePermissions,
  area: PermissionArea,
  key: string,
  on: boolean,
): RolePermissions {
  const actions = new Set(permissions[area.code] ?? [])
  if (on) {
    actions.add(key)
    actions.add(READ)
  } else if (key === READ) {
    actions.clear()
  } else {
    actions.delete(key)
  }
  return withActions(permissions, area, actions)
}

/** Ticks or unticks every action in an area */
export function toggleArea(
  permissions: RolePermissions,
  area: PermissionArea,
  on: boolean,
): RolePermissions {
  return withActions(permissions, area, new Set(on ? area.actions.map((a) => a.key) : []))
}

/**
 * Whether a role may hold an area. Areas that show every organisation's data are only for the
 * Super Admin role; new roles are for merchants.
 */
export function canHoldArea(role: Pick<Role, 'appliesTo'> | undefined, area: PermissionArea) {
  if (role?.appliesTo === 'fintara') return true
  if (role?.appliesTo === 'bank') return area.bankActions.length > 0
  return area.allowedForMerchants
}

/** Whether a role may hold one action of an area: the Bank role only what bank users can use. */
export function canHoldAction(
  role: Pick<Role, 'appliesTo'> | undefined,
  area: PermissionArea,
  actionKey: string,
) {
  if (!canHoldArea(role, area)) return false
  return role?.appliesTo !== 'bank' || area.bankActions.includes(actionKey)
}
