/**
 * Single source of truth for permission keys the frontend knows about.
 * Must match the keys returned by the permissions API.
 */
export const PERMISSIONS = {
  DASHBOARD_VIEW: 'dashboard:view',
  TRANSACTIONS_READ: 'transactions:read',
  TRANSACTIONS_EXPORT: 'transactions:export',
  ISSUING_BANKS_READ: 'issuing_banks:read',
  ISSUING_BANKS_MANAGE: 'issuing_banks:manage',
  MERCHANTS_READ: 'merchants:read',
  MERCHANTS_MANAGE: 'merchants:manage',
  USERS_READ: 'users:read',
  USERS_MANAGE: 'users:manage',
  USERS_CREATE: 'users:create',
  USERS_UPDATE: 'users:update',
  USERS_DEACTIVATE: 'users:deactivate',
  USERS_LOCK: 'users:lock',
  USERS_RESET_PASSWORD: 'users:reset_password',
  USERS_RESET_TWO_FACTOR: 'users:reset_two_factor',
  ROLES_READ: 'roles:read',
  ROLES_CREATE: 'roles:create',
  ROLES_UPDATE: 'roles:update',
  ROLES_DELETE: 'roles:delete',
  /** Digital Lending: see the Loans dashboard and applications */
  LENDING_READ: 'lending:read',
  /** Digital Lending: start applications and take them through to the down payment */
  LENDING_CREATE: 'lending:create',
  /** Rewards: see the reward history (bank users: their own bank's) */
  REWARDS_READ: 'rewards:read',
  /** Rewards: issue rewards with the bank's engine credentials (bank users only) */
  REWARDS_CREATE: 'rewards:create',
} as const

export type Permission = (typeof PERMISSIONS)[keyof typeof PERMISSIONS]

export function hasAll(granted: readonly string[], required: readonly Permission[]) {
  return required.every((p) => granted.includes(p))
}

export function hasAny(granted: readonly string[], required: readonly Permission[]) {
  return required.some((p) => granted.includes(p))
}
