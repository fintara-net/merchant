import { z } from 'zod'
import { emailField, phoneField } from '@/lib/schemas'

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

export const merchantFormSchema = z.object({
  name: z.string().trim().min(2, 'Merchant name is required').max(100, 'Merchant name is too long'),
  merchantCode: z
    .string()
    .trim()
    .toUpperCase()
    // Transactions carry this code as their merchantId, so it fits a real MID such as MER-0001
    .regex(/^[A-Z0-9][A-Z0-9-]{1,18}[A-Z0-9]$/, 'Use 3–20 capital letters, numbers or hyphens'),
  panNumber: z
    .string()
    .trim()
    .regex(/^\d{9}$/, 'PAN number must be 9 digits'),
  phoneNumber: phoneField,
  email: emailField,
  status: z.enum(MERCHANT_STATUSES),
})
export type MerchantFormInput = z.input<typeof merchantFormSchema>
export type MerchantFormValues = z.output<typeof merchantFormSchema>
