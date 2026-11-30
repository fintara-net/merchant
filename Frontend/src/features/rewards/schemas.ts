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
  /** An opaque name for the secret on the server. Never the secret itself. */
  secretReference: z.string().nullable(),
  /** Whether the server has a usable secret for this bank. The secret itself never leaves it. */
  secretAvailable: z.boolean(),
  /** "stored": saved from this dashboard (encrypted on the server). "configuration": legacy server setting. */
  secretSource: z.enum(['stored', 'configuration']).nullable(),
  secretUpdatedAt: z.string().nullable(),
  /** Whether the server can save secrets from the dashboard (its encryption key is set). */
  secretStorageReady: z.boolean(),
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

/** Engine secrets as the engine shows them; also how a secret pasted as a client ID is spotted */
const LOOKS_LIKE_ENGINE_SECRET = /^[0-9a-fA-F]{64}$/
/** Printable characters, no spaces, 16–256 long (the server checks the same) */
const SECRET_PATTERN = /^[\x21-\x7E]{16,256}$/

/**
 * The set-up form. The secret is write-only: it is sent only when `replaceSecret` is on (always
 * on for a first set-up) and never comes back from the server. Messages never repeat it.
 */
export const rewardIntegrationFormSchema = z
  .object({
    engineClientId: z
      .string()
      .trim()
      .min(1, 'Enter the engine client id')
      .max(64, 'Use 64 characters or fewer')
      .refine((v) => !LOOKS_LIKE_ENGINE_SECRET.test(v), {
        message:
          'This looks like the engine secret, not the client ID. Put the secret in the secret field.',
      }),
    replaceSecret: z.boolean(),
    secret: z.string(),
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
  .superRefine((v, ctx) => {
    if (!v.replaceSecret) return
    if (v.secret === '') {
      ctx.addIssue({ code: 'custom', path: ['secret'], message: 'Enter the engine secret' })
    } else if (!SECRET_PATTERN.test(v.secret)) {
      ctx.addIssue({
        code: 'custom',
        path: ['secret'],
        message: 'Paste the secret exactly as the engine showed it: 16–256 characters, no spaces',
      })
    } else if (v.secret === v.engineClientId) {
      ctx.addIssue({
        code: 'custom',
        path: ['secret'],
        message: "The secret can't be the same as the client ID",
      })
    }
  })
  .refine((v) => new Set(v.products.map((p) => p.code)).size === v.products.length, {
    path: ['products'],
    message: 'Each product code can only be listed once',
  })
export type RewardIntegrationFormInput = z.input<typeof rewardIntegrationFormSchema>
export type RewardIntegrationFormValues = z.output<typeof rewardIntegrationFormSchema>
