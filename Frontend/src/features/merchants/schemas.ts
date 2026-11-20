import { z } from 'zod'

export const MERCHANT_STATUSES = ['active', 'inactive'] as const
export type MerchantStatus = (typeof MERCHANT_STATUSES)[number]

/** Where onboarding has got to. Only active merchants can have users. */
export const ONBOARDING_STATUSES = ['draft', 'submitted', 'active'] as const
export type OnboardingStatus = (typeof ONBOARDING_STATUSES)[number]
export const ONBOARDING_STATUS_LABELS: Record<OnboardingStatus, string> = {
  draft: 'Draft',
  submitted: 'Submitted',
  active: 'Onboarded',
}

export const merchantSchema = z.object({
  id: z.string(),
  name: z.string(),
  /** Our own merchant ID, e.g. "MER00012" */
  merchantCode: z.string(),
  /** Nepal PAN/VAT registration number */
  panNumber: z.string(),
  phoneNumber: z.string(),
  email: z.string(),
  status: z.enum(MERCHANT_STATUSES),
  /** Older servers don't send it; their merchants are all onboarded */
  onboardingStatus: z.enum(ONBOARDING_STATUSES).catch('active'),
})
export type Merchant = z.infer<typeof merchantSchema>
