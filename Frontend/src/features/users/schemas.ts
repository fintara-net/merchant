import { z } from 'zod'
import { emailField, personNameField, phoneField, usernameField } from '@/lib/schemas'

/**
 * Who the user works for decides which data they can see:
 * - super-admin: Fintara staff, sees everything, no organisation
 * - bank: belongs to one issuing bank, sees only that bank's transactions
 * - merchant: belongs to one merchant, sees only that merchant's transactions
 */
export const USER_TYPES = ['super-admin', 'bank', 'merchant'] as const
export type UserType = (typeof USER_TYPES)[number]
export const USER_TYPE_LABELS: Record<UserType, string> = {
  'super-admin': 'Super Admin',
  bank: 'Bank',
  merchant: 'Merchant',
}
/**
 * Types the super admin can create from the Users page. There is only ever one
 * super admin (the backend refuses to create another).
 */
export const CREATABLE_USER_TYPES: readonly UserType[] = ['bank', 'merchant']

export const USER_STATUSES = ['active', 'inactive'] as const

/** not-emailed: the password was shown once (or the user predates emailing) */
export const CREDENTIAL_DELIVERIES = [
  'not-emailed',
  'pending',
  'delivered',
  'not-delivered',
] as const
export type CredentialDelivery = (typeof CREDENTIAL_DELIVERIES)[number]

export const managedUserSchema = z.object({
  id: z.string(),
  username: z.string(),
  firstName: z.string(),
  /** null when the user has no middle name */
  middleName: z.string().nullable(),
  lastName: z.string(),
  phoneNumber: z.string(),
  email: z.string(),
  /** Can't change after the user is created */
  userType: z.enum(USER_TYPES),
  /** Issuing bank id; set only for bank users */
  bankId: z.string().nullable(),
  /** Merchant id; set only for merchant users */
  merchantId: z.string().nullable(),
  status: z.enum(USER_STATUSES),
  /** Locked users can't sign in until unlocked (separate from active/inactive) */
  locked: z.boolean(),
  /** The main super admin: can't be locked or deactivated */
  isProtected: z.boolean(),
  /** Has set up an authenticator app */
  twoFactorEnabled: z.boolean(),
  /** Whether the sign-in details were emailed, and whether that worked */
  credentialDelivery: z.enum(CREDENTIAL_DELIVERIES).catch('not-emailed').default('not-emailed'),
  /**
   * What the user may do, e.g. "merchant-viewer". Defaults to null because the frontend and
   * backend deploy separately, so this page must still load on a backend without roles.
   */
  roleCode: z.string().nullable().default(null),
  /** The role's display name, e.g. "Viewer" */
  roleName: z.string().nullable().default(null),
  /** Where a merchant user works ("Works at"); both null: the whole merchant */
  branchId: z.string().nullable().default(null),
  branchName: z.string().nullable().default(null),
  outletId: z.string().nullable().default(null),
  outletName: z.string().nullable().default(null),
})
export type ManagedUser = z.infer<typeof managedUserSchema>

export const merchantRoleSchema = z.object({
  code: z.string(),
  name: z.string(),
  description: z.string(),
})

export const userFormSchema = z
  .object({
    username: usernameField,
    firstName: personNameField('First name'),
    /** '' when there's no middle name */
    middleName: z.string().trim().max(50, 'At most 50 characters'),
    lastName: personNameField('Last name'),
    phoneNumber: phoneField,
    email: emailField,
    userType: z.enum(USER_TYPES),
    /** '' when no bank is selected */
    bankId: z.string(),
    /** '' when no merchant is selected */
    merchantId: z.string(),
    status: z.enum(USER_STATUSES),
    /** Only merchant users have a role to choose */
    roleCode: z.string().default(''),
    /** A branch or outlet manager's branch; '' when none */
    branchId: z.string().default(''),
    /** An outlet manager's outlet; '' when none */
    outletId: z.string().default(''),
    /** New users only: email the sign-in details instead of showing the password once */
    emailCredentials: z.boolean().default(false),
  })
  .refine((v) => v.userType !== 'bank' || v.bankId !== '', {
    path: ['bankId'],
    message: "Select the user's bank",
  })
  .refine((v) => v.userType !== 'merchant' || v.merchantId !== '', {
    path: ['merchantId'],
    message: "Select the user's merchant",
  })
  .refine((v) => v.userType !== 'merchant' || v.roleCode !== '', {
    path: ['roleCode'],
    message: "Select the user's role",
  })
  // Keep only the link that matches the type, so a user can never end up
  // tied to both a bank and a merchant
  .transform((v) => ({
    ...v,
    bankId: v.userType === 'bank' ? v.bankId : '',
    merchantId: v.userType === 'merchant' ? v.merchantId : '',
    roleCode: v.userType === 'merchant' ? v.roleCode : '',
    branchId: v.userType === 'merchant' ? v.branchId : '',
    outletId: v.userType === 'merchant' ? v.outletId : '',
  }))
export type UserFormInput = z.input<typeof userFormSchema>
export type UserFormValues = z.output<typeof userFormSchema>

export const usersSearchSchema = z.object({
  type: z.enum(USER_TYPES).optional().catch(undefined),
  /** Show only the users of one merchant (from the Merchants page "Manage users" link) */
  merchant: z.string().optional().catch(undefined),
  /** A branch's or an outlet's id (merchant users, or Fintara with a merchant chosen) */
  branch: z.string().optional().catch(undefined),
  outlet: z.string().optional().catch(undefined),
  page: z.number().int().positive().optional().catch(undefined),
  pageSize: z.number().int().positive().max(100).optional().catch(undefined),
})

/** "Prakash Kumar Paudel" — skips the middle name when there isn't one */
export function fullName(user: Pick<ManagedUser, 'firstName' | 'middleName' | 'lastName'>) {
  return [user.firstName, user.middleName, user.lastName].filter(Boolean).join(' ')
}
