import { z } from 'zod'
import { paginated } from '@/lib/schemas'

// ── What the server sends ─────────────────────────────────────────────

export const rewardProductSchema = z.object({
  code: z.string(),
  name: z.string(),
  /** Payout rewards (e.g. a Khalti top-up) go to the customer's mobile number */
  requiresMobileNumber: z.boolean(),
})
export type RewardProduct = z.infer<typeof rewardProductSchema>

export const rewardCatalogSchema = z.object({
  canIssue: z.boolean(),
  /** Why issuing is off for this bank right now, when it is */
  unavailable: z.string().nullable(),
  products: z.array(rewardProductSchema),
})
export type RewardCatalog = z.infer<typeof rewardCatalogSchema>

export const REWARD_STATUSES = ['pending', 'succeeded', 'failed', 'unknown'] as const
export type RewardStatus = (typeof REWARD_STATUSES)[number]
export const REWARD_STATUS_LABELS: Record<RewardStatus, string> = {
  pending: 'Processing',
  succeeded: 'Issued',
  failed: 'Failed',
  unknown: 'Check needed',
}

export const rewardIssuanceSchema = z.object({
  id: z.string(),
  bankId: z.string(),
  bankName: z.string(),
  productCode: z.string(),
  productName: z.string(),
  status: z.enum(REWARD_STATUSES),
  /** Only ever the masked number, e.g. ******4567 */
  mobileNumber: z.string().nullable(),
  customerReference: z.string().nullable(),
  voucherCode: z.string().nullable(),
  voucherExpiresAt: z.string().nullable(),
  /** Rupees */
  amount: z.number().nullable(),
  failureReason: z.string().nullable(),
  warning: z.string().nullable(),
  engineRequestId: z.string().nullable(),
  engineTransactionId: z.string().nullable(),
  issuedBy: z.string(),
  createdAt: z.string(),
  completedAt: z.string().nullable(),
})
export type RewardIssuance = z.infer<typeof rewardIssuanceSchema>

export const rewardIssuancePageSchema = paginated(rewardIssuanceSchema)

export const rewardIntegrationSchema = z.object({
  bankId: z.string(),
  bankName: z.string(),
  configured: z.boolean(),
  engineClientId: z.string().nullable(),
  secretReference: z.string().nullable(),
  /** Whether the server has a value for the secret reference. The value itself never leaves it. */
  secretAvailable: z.boolean(),
  isActive: z.boolean(),
  products: z.array(rewardProductSchema.extend({ isActive: z.boolean() })),
})
export type RewardIntegration = z.infer<typeof rewardIntegrationSchema>

// ── Address bar ───────────────────────────────────────────────────────

export const REWARD_PAGE_SIZES = [25, 50, 100] as const

export const rewardSearchSchema = z.object({
  status: z.enum(REWARD_STATUSES).optional(),
  /** Super admin only; the server ignores it for bank users */
  bank: z.string().optional(),
  q: z.string().optional(),
  page: z.number().int().positive().optional(),
  pageSize: z.number().int().positive().optional(),
})
export type RewardSearch = z.infer<typeof rewardSearchSchema>

// ── Forms ─────────────────────────────────────────────────────────────

/** Nepal mobile numbers, as Khalti and Digital Lending take them */
export const MOBILE_PATTERN = /^9[78]\d{8}$/

/** The issue form. Whether a mobile number is needed depends on the reward chosen. */
export const issueRewardFormSchema = (products: readonly RewardProduct[]) =>
  z
    .object({
      productCode: z.string().min(1, 'Choose a reward'),
      mobileNumber: z
        .string()
        .trim()
        .refine((v) => v === '' || MOBILE_PATTERN.test(v), {
          message: 'Enter a 10-digit number starting with 98 or 97',
        }),
      customerReference: z
        .string()
        .trim()
        .max(64, 'Use 64 characters or fewer')
        .regex(/^[A-Za-z0-9 ._/-]*$/, 'Use letters, digits, spaces and . _ / - only'),
    })
    .refine(
      (v) =>
        v.mobileNumber !== '' ||
        !products.find((p) => p.code === v.productCode)?.requiresMobileNumber,
      { path: ['mobileNumber'], message: "Enter the customer's mobile number" },
    )
export type IssueRewardFormValues = z.output<ReturnType<typeof issueRewardFormSchema>>

/** A secret's name in server configuration: letters, digits, - and _ */
export const SECRET_REFERENCE_PATTERN = /^[A-Za-z0-9_-]{1,64}$/

export const rewardIntegrationFormSchema = z
  .object({
    engineClientId: z
      .string()
      .trim()
      .min(1, 'Enter the engine client id')
      .max(64, 'Use 64 characters or fewer'),
    secretReference: z
      .string()
      .trim()
      .regex(SECRET_REFERENCE_PATTERN, "Use up to 64 letters, digits, '-' and '_'"),
    isActive: z.boolean(),
    products: z.array(
      z.object({
        code: z.string().trim().min(1, 'Enter the product code').max(64, 'Too long'),
        name: z.string().trim().min(1, 'Enter a name').max(100, 'Too long'),
        requiresMobileNumber: z.boolean(),
        isActive: z.boolean(),
      }),
    ),
  })
  .refine((v) => new Set(v.products.map((p) => p.code)).size === v.products.length, {
    path: ['products'],
    message: 'Each product code can only be listed once',
  })
export type RewardIntegrationFormInput = z.input<typeof rewardIntegrationFormSchema>
export type RewardIntegrationFormValues = z.output<typeof rewardIntegrationFormSchema>
