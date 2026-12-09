import type { UserType } from './schemas'

/**
 * How User Management lays out its users. The super admin sees Fintara and bank users as a
 * list ("others") and merchant users grouped per merchant ("merchants"), each following the
 * user type filter. With neither (one merchant chosen, or a merchant or bank user signed in)
 * it is one flat list, as before.
 */
export function userListLayout({
  viewer,
  type,
  merchant,
}: {
  /** The signed-in user's type */
  viewer: UserType | undefined
  type?: UserType
  merchant?: string
}): { others: boolean; merchants: boolean } {
  if (viewer !== 'super-admin' || merchant) return { others: false, merchants: false }
  return { others: type !== 'merchant', merchants: !type || type === 'merchant' }
}
