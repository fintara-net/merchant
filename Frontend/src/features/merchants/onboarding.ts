import { z } from 'zod'
import { emailField, phoneField } from '@/lib/schemas'
import { ONBOARDING_STATUSES } from './schemas'

// Merchant onboarding: one form per step, each saved to the server on "Save and continue".
// Rules match the backend's onboarding validators.

// ── Steps ─────────────────────────────────────────────────────

export const ONBOARDING_STEPS = [
  { key: 'company', label: 'Company', hint: 'Name, PAN/VAT and registration' },
  { key: 'shareholders', label: 'Shareholders', hint: 'Owners and company documents' },
  { key: 'contacts', label: 'Contacts', hint: 'Sales, operations and finance' },
  { key: 'outlets', label: 'Branches and outlets', hint: 'Stores and their terminals' },
  { key: 'business', label: 'Business', hint: 'Type and nature of business' },
  { key: 'settlement', label: 'Settlement accounts', hint: 'Bank accounts and cheque copies' },
  { key: 'review', label: 'Review and submit', hint: 'Check everything, then submit' },
] as const
export type OnboardingStepKey = (typeof ONBOARDING_STEPS)[number]['key']
export const ONBOARDING_STEP_KEYS = ONBOARDING_STEPS.map((s) => s.key) as [
  OnboardingStepKey,
  ...OnboardingStepKey[],
]

/** The step after this one */
export function nextStep(step: OnboardingStepKey): OnboardingStepKey {
  const i = ONBOARDING_STEP_KEYS.indexOf(step)
  return ONBOARDING_STEP_KEYS[Math.min(i + 1, ONBOARDING_STEP_KEYS.length - 1)] ?? 'review'
}

/** The step before this one, or null on the first */
export function previousStep(step: OnboardingStepKey): OnboardingStepKey | null {
  const i = ONBOARDING_STEP_KEYS.indexOf(step)
  return i > 0 ? (ONBOARDING_STEP_KEYS[i - 1] ?? null) : null
}

/** URL search params for the onboarding page; a missing id starts a new merchant */
export const onboardingSearchSchema = z.object({
  id: z.string().optional().catch(undefined),
  step: z.enum(ONBOARDING_STEP_KEYS).optional().catch(undefined),
})

export const MAX_SHAREHOLDERS = 20
export const MAX_BRANCHES = 50
export const MAX_OUTLETS_PER_BRANCH = 50
export const MAX_TERMINALS_PER_OUTLET = 10

// ── Documents ─────────────────────────────────────────────────
// A file is uploaded as soon as it's picked (to private storage) and attached when its step is
// saved. The server checks the real bytes; the type and size here only give quicker feedback.

export const DOCUMENT_TYPES = ['application/pdf', 'image/jpeg', 'image/png'] as const
export const DOCUMENT_ACCEPT = '.pdf,.jpg,.jpeg,.png'
export const MAX_DOCUMENT_BYTES = 5 * 1024 * 1024

/** What an upload is for, as the server names it */
export type DocumentKind = 'registration' | 'pan-vat' | 'cheque'

export const documentSchema = z.object({
  fileName: z.string(),
  contentType: z.string(),
  sizeBytes: z.number(),
  /** Saved and in storage. False only for documents saved before files were stored. */
  stored: z.boolean().optional(),
  /** Just uploaded, waiting for the step to be saved: sent in the document's slot */
  uploadId: z.string().optional(),
  /** Where a stored file is downloaded from, e.g. "registration" or "cheque/{outletId}" */
  path: z.string().optional(),
})
export type DocumentValue = z.infer<typeof documentSchema>

/** A required document: a new upload, or a file stored before */
const requiredDocument = (label: string) =>
  documentSchema
    .nullable()
    .refine((d) => d !== null && (!!d.uploadId || d.stored === true), `Attach the ${label}`)

/** The type and size a file must have before it's uploaded; null when it's fine */
export function documentProblem(file: File): string | null {
  if (!(DOCUMENT_TYPES as readonly string[]).includes(file.type))
    return 'Use a PDF, JPG or PNG file'
  if (file.size === 0) return 'This file is empty'
  if (file.size > MAX_DOCUMENT_BYTES) return 'The file must be 5 MB or smaller'
  return null
}

// ── Step 1: company ───────────────────────────────────────────

/** Today's date in Nepal (YYYY-MM-DD), so the date picker can't go past it */
export function nepalToday(now = new Date()) {
  return new Date(now.getTime() + (5 * 60 + 45) * 60_000).toISOString().slice(0, 10)
}

/** Whole years since a YYYY-MM-DD date, or null when the date isn't complete */
export function yearsSince(date: string, today = nepalToday()) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(date) || date > today) return null
  // Both are YYYY-MM-DD, so the year is the first 4 characters and month-day the last 5
  const years = Number(today.slice(0, 4)) - Number(date.slice(0, 4))
  return today.slice(5) < date.slice(5) ? years - 1 : years
}

export const companyFormSchema = z.object({
  name: z.string().trim().min(2, 'Company name is required').max(100, 'Company name is too long'),
  merchantCode: z
    .string()
    .trim()
    .toUpperCase()
    // Transactions carry this code as their merchantId, so it fits a real MID such as MER-0001
    .regex(/^[A-Z0-9][A-Z0-9-]{1,18}[A-Z0-9]$/, 'Use 3–20 capital letters, numbers or hyphens'),
  panNumber: z
    .string()
    .trim()
    .regex(/^\d{9}$/, 'PAN/VAT number must be 9 digits'),
  registrationNumber: z
    .string()
    .trim()
    .min(1, 'Registration number is required')
    .max(50, 'Registration number is too long')
    .regex(
      /^[A-Za-z0-9][A-Za-z0-9 ./-]*$/,
      'Use letters, numbers, spaces, dots, slashes or hyphens',
    ),
  registrationDate: z
    .string()
    .regex(/^\d{4}-\d{2}-\d{2}$/, 'Registration date is required')
    .refine((d) => d >= '1900-01-01', 'Enter a real registration date')
    .refine((d) => d <= nepalToday(), "Registration date can't be in the future"),
  phoneNumber: phoneField,
  email: emailField,
})
export type CompanyFormInput = z.input<typeof companyFormSchema>
export type CompanyFormValues = z.output<typeof companyFormSchema>

// ── Step 2: shareholders ──────────────────────────────────────

const personName = z.string().trim().min(2, 'Name is required').max(100, 'Name is too long')

const sharePercent = z
  .string()
  .trim()
  .regex(/^\d{1,3}(\.\d{1,2})?$/, 'Enter a share such as 25 or 33.33')
  .transform(Number)
  .refine((n) => n > 0, 'Share must be more than 0%')
  .refine((n) => n <= 100, "Share can't be more than 100%")

/** Sum of shares, counted in hundredths so 33.33 + 33.33 + 33.34 is exactly 100 */
export const shareTotal = (shares: string[]) =>
  shares.reduce((sum, s) => {
    const n = Number(s)
    return sum + (s.trim() !== '' && Number.isFinite(n) ? Math.round(n * 100) : 0)
  }, 0) / 100

export const shareholdersFormSchema = z.object({
  shareholders: z
    .array(
      z.object({
        name: personName,
        sharePercent,
        phoneNumber: phoneField,
        email: emailField,
      }),
    )
    .min(1, 'Add at least one shareholder')
    .max(MAX_SHAREHOLDERS, `Add at most ${MAX_SHAREHOLDERS} shareholders`)
    .refine(
      (list) => list.reduce((sum, s) => sum + Math.round(s.sharePercent * 100), 0) === 10_000,
      'Shares must add up to exactly 100%',
    ),
  registrationCertificate: requiredDocument('company registration certificate'),
  panVatCertificate: requiredDocument('PAN/VAT certificate'),
})
export type ShareholdersFormInput = z.input<typeof shareholdersFormSchema>
export type ShareholdersFormValues = z.output<typeof shareholdersFormSchema>
export const emptyShareholder = (): ShareholdersFormInput['shareholders'][number] => ({
  name: '',
  sharePercent: '',
  phoneNumber: '',
  email: '',
})

// ── Step 3: contacts ──────────────────────────────────────────

export const CONTACT_ROLES = [
  { key: 'sales', label: 'Sales and marketing' },
  { key: 'operations', label: 'Operations' },
  { key: 'finance', label: 'Finance' },
] as const

const contact = z.object({ name: personName, phoneNumber: phoneField, email: emailField })
export const contactsFormSchema = z.object({
  sales: contact,
  operations: contact,
  finance: contact,
})
export type ContactsFormInput = z.input<typeof contactsFormSchema>
export type ContactsFormValues = z.output<typeof contactsFormSchema>
const emptyContact = { name: '', phoneNumber: '', email: '' }

// ── Step 4: branches, outlets and terminals ───────────────────

const contactNumber = z
  .string()
  .trim()
  .regex(/^[0-9+][0-9 -]{5,19}$/, 'Enter a phone number, e.g. 9801234567 or 01-4412345')

/** "tid-01, TID-02" → ["TID-01", "TID-02"] */
export const parseTerminals = (text: string) =>
  text
    .split(/[\s,]+/)
    .map((t) => t.trim().toUpperCase())
    .filter(Boolean)

const terminals = z
  .string()
  .transform(parseTerminals)
  .refine(
    (list) => list.length <= MAX_TERMINALS_PER_OUTLET,
    `An outlet can have at most ${MAX_TERMINALS_PER_OUTLET} terminals`,
  )
  .refine(
    (list) => list.every((t) => /^[A-Z0-9-]{1,50}$/.test(t)),
    'Terminal IDs use letters, numbers or hyphens, separated by commas',
  )

export const outletsFormSchema = z.object({
  branches: z
    .array(
      z.object({
        /** Set once saved, so the branch keeps its identity */
        id: z.string().optional(),
        name: z.string().trim().min(2, 'Branch name is required').max(100, 'Name is too long'),
        contactNumber,
        outlets: z
          .array(
            z.object({
              id: z.string().optional(),
              name: z
                .string()
                .trim()
                .min(2, 'Outlet name is required')
                .max(100, 'Name is too long'),
              contactNumber,
              terminals,
            }),
          )
          .max(
            MAX_OUTLETS_PER_BRANCH,
            `A branch can have at most ${MAX_OUTLETS_PER_BRANCH} outlets`,
          ),
      }),
    )
    .min(1, 'Add at least one branch')
    .max(MAX_BRANCHES, `Add at most ${MAX_BRANCHES} branches`)
    .superRefine((branches, ctx) => {
      const seen = new Set<string>()
      for (const tid of branches.flatMap((b) => b.outlets.flatMap((o) => o.terminals))) {
        if (seen.has(tid)) {
          ctx.addIssue({ code: 'custom', message: `Terminal ${tid} is entered more than once` })
          return
        }
        seen.add(tid)
      }
    }),
})
export type OutletsFormInput = z.input<typeof outletsFormSchema>
export type OutletsFormValues = z.output<typeof outletsFormSchema>
export type BranchFormInput = OutletsFormInput['branches'][number]
export type OutletFormInput = BranchFormInput['outlets'][number]
export const emptyOutlet = (): OutletFormInput => ({ name: '', contactNumber: '', terminals: '' })
export const emptyBranch = (): BranchFormInput => ({
  name: '',
  contactNumber: '',
  outlets: [emptyOutlet()],
})

// ── Step 5: business ──────────────────────────────────────────

export const BUSINESS_TYPES = [
  { value: 'sole-proprietorship', label: 'Sole proprietorship' },
  { value: 'partnership', label: 'Partnership' },
  { value: 'private-limited', label: 'Private limited company' },
  { value: 'public-limited', label: 'Public limited company' },
  { value: 'cooperative', label: 'Cooperative' },
  { value: 'ngo', label: 'NGO or INGO' },
  { value: 'government', label: 'Government body' },
] as const

export const BUSINESS_NATURES = [
  { value: 'retail', label: 'Retail' },
  { value: 'grocery', label: 'Grocery and supermarket' },
  { value: 'restaurant', label: 'Restaurant and café' },
  { value: 'hotel-travel', label: 'Hotel and travel' },
  { value: 'electronics', label: 'Electronics' },
  { value: 'fashion', label: 'Fashion and apparel' },
  { value: 'health-pharmacy', label: 'Health and pharmacy' },
  { value: 'education', label: 'Education' },
  { value: 'fuel', label: 'Fuel station' },
  { value: 'services', label: 'Services' },
  { value: 'e-commerce', label: 'E-commerce' },
  { value: 'other', label: 'Other' },
] as const

const oneOf = (options: readonly { value: string }[], message: string) =>
  z.string().refine((v) => options.some((o) => o.value === v), message)

export const businessFormSchema = z.object({
  businessType: oneOf(BUSINESS_TYPES, 'Select the type of business'),
  businessNature: oneOf(BUSINESS_NATURES, 'Select the nature of business'),
})
export type BusinessFormInput = z.input<typeof businessFormSchema>
export type BusinessFormValues = z.output<typeof businessFormSchema>

export const labelOf = (options: readonly { value: string; label: string }[], value: string) =>
  options.find((o) => o.value === value)?.label ?? value

// ── Step 6: settlement accounts ───────────────────────────────

const account = {
  bankName: z.string().trim().min(2, 'Bank name is required').max(100, 'Bank name is too long'),
  accountName: z
    .string()
    .trim()
    .min(2, 'Account name is required')
    .max(100, 'Account name is too long'),
  accountNumber: z
    .string()
    .trim()
    .regex(/^[A-Za-z0-9]{5,30}$/, 'Use 5–30 letters or numbers, without spaces'),
  bankBranch: z.string().trim().min(2, 'Bank branch is required').max(100, 'Name is too long'),
  cheque: requiredDocument('copy of a cheque'),
}

export const settlementFormSchema = z.object({
  company: z.object(account),
  outletAccounts: z
    .array(z.object({ outletId: z.string().min(1, 'Select the outlet'), ...account }))
    .refine(
      (list) => new Set(list.map((a) => a.outletId)).size === list.length,
      'Each outlet can have only one account',
    ),
})
export type SettlementFormInput = z.input<typeof settlementFormSchema>
export type SettlementFormValues = z.output<typeof settlementFormSchema>
export type AccountFormInput = SettlementFormInput['company']
export const emptyAccount = (): AccountFormInput => ({
  bankName: '',
  accountName: '',
  accountNumber: '',
  bankBranch: '',
  cheque: null,
})

// ── Saved onboarding (server response) ────────────────────────

const savedContact = z.object({ name: z.string(), phoneNumber: z.string(), email: z.string() })
const savedAccount = z.object({
  outletId: z.string().nullable(),
  bankName: z.string(),
  accountName: z.string(),
  accountNumber: z.string(),
  bankBranch: z.string(),
  cheque: documentSchema,
})

export const onboardingSchema = z.object({
  id: z.string(),
  status: z.enum(ONBOARDING_STATUSES),
  completedSteps: z.array(z.string()),
  company: z.object({
    name: z.string(),
    merchantCode: z.string(),
    panNumber: z.string(),
    registrationNumber: z.string(),
    /** YYYY-MM-DD; empty for merchants added before onboarding existed */
    registrationDate: z.string().nullable(),
    phoneNumber: z.string(),
    email: z.string(),
  }),
  shareholders: z.object({
    shareholders: z.array(
      z.object({
        name: z.string(),
        sharePercent: z.number(),
        phoneNumber: z.string(),
        email: z.string(),
      }),
    ),
    registrationCertificate: documentSchema.nullable(),
    panVatCertificate: documentSchema.nullable(),
  }),
  contacts: z.object({
    sales: savedContact.nullable(),
    operations: savedContact.nullable(),
    finance: savedContact.nullable(),
  }),
  branches: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      contactNumber: z.string(),
      outlets: z.array(
        z.object({
          id: z.string(),
          name: z.string(),
          contactNumber: z.string(),
          terminals: z.array(z.string()),
        }),
      ),
    }),
  ),
  business: z.object({ businessType: z.string(), businessNature: z.string() }).nullable(),
  settlement: z.object({
    company: savedAccount.nullable(),
    outletAccounts: z.array(savedAccount),
  }),
})
export type MerchantOnboarding = z.infer<typeof onboardingSchema>

/** Every outlet, labelled with its branch, for choosing an outlet's account */
export const outletChoices = (onboarding: MerchantOnboarding) =>
  onboarding.branches.flatMap((b) =>
    b.outlets.map((o) => ({ id: o.id, label: `${o.name} (${b.name})` })),
  )

// ── Saved values → form defaults ──────────────────────────────

/** A saved document, with where to download it from */
const savedDocument = (d: DocumentValue | null, path: string): DocumentValue | null =>
  d && { ...d, path }

/** Download paths, relative to /merchants/{id}/onboarding/documents/ */
export const documentPath = {
  registration: 'registration',
  panVat: 'pan-vat',
  cheque: (outletId: string | null) => (outletId ? `cheque/${outletId}` : 'cheque'),
}

export function shareholdersDefaults(o: MerchantOnboarding): ShareholdersFormInput {
  const list = o.shareholders.shareholders
  return {
    shareholders: list.length
      ? list.map((s) => ({ ...s, sharePercent: String(s.sharePercent) }))
      : [emptyShareholder()],
    registrationCertificate: savedDocument(
      o.shareholders.registrationCertificate,
      documentPath.registration,
    ),
    panVatCertificate: savedDocument(o.shareholders.panVatCertificate, documentPath.panVat),
  }
}

export const contactsDefaults = (o: MerchantOnboarding): ContactsFormInput => ({
  sales: o.contacts.sales ?? emptyContact,
  operations: o.contacts.operations ?? emptyContact,
  finance: o.contacts.finance ?? emptyContact,
})

export const outletsDefaults = (o: MerchantOnboarding): OutletsFormInput => ({
  branches: o.branches.length
    ? o.branches.map((b) => ({
        id: b.id,
        name: b.name,
        contactNumber: b.contactNumber,
        outlets: b.outlets.map((x) => ({
          id: x.id,
          name: x.name,
          contactNumber: x.contactNumber,
          terminals: x.terminals.join(', '),
        })),
      }))
    : [emptyBranch()],
})

export const businessDefaults = (o: MerchantOnboarding): BusinessFormInput => ({
  businessType: o.business?.businessType ?? '',
  businessNature: o.business?.businessNature ?? '',
})

const accountDefaults = (a: z.infer<typeof savedAccount>): AccountFormInput => ({
  bankName: a.bankName,
  accountName: a.accountName,
  accountNumber: a.accountNumber,
  bankBranch: a.bankBranch,
  cheque: savedDocument(a.cheque, documentPath.cheque(a.outletId)),
})

export const settlementDefaults = (o: MerchantOnboarding): SettlementFormInput => ({
  company: o.settlement.company ? accountDefaults(o.settlement.company) : emptyAccount(),
  outletAccounts: o.settlement.outletAccounts.map((a) => ({
    outletId: a.outletId ?? '',
    ...accountDefaults(a),
  })),
})

// ── Sample data, for trying the flow in development ───────────

const digits = (n: number) =>
  Array.from({ length: n }, () => Math.floor(Math.random() * 10)).join('')

/** Random code, PAN and terminals so each sample merchant is unique */
export const sampleCompany = (): CompanyFormInput => ({
  name: `Sample Traders ${digits(3)} Pvt Ltd`,
  merchantCode: `MER-${digits(5)}`,
  panNumber: `6${digits(8)}`,
  registrationNumber: `REG-${digits(4)}/${digits(2)}`,
  registrationDate: '2016-07-15',
  phoneNumber: `98${digits(8)}`,
  email: `accounts${digits(3)}@sample.test`,
})

export const sampleShareholders = (): ShareholdersFormInput => ({
  shareholders: [
    {
      name: 'Ram Bahadur Thapa',
      sharePercent: '60',
      phoneNumber: `98${digits(8)}`,
      email: 'ram@sample.test',
    },
    {
      name: 'Sita Kumari Shrestha',
      sharePercent: '40',
      phoneNumber: `98${digits(8)}`,
      email: 'sita@sample.test',
    },
  ],
  // Files can't be made up: the step keeps whatever is already attached
  registrationCertificate: null,
  panVatCertificate: null,
})

export const sampleContacts = (): ContactsFormInput => ({
  sales: { name: 'Hari Prasad Koirala', phoneNumber: `98${digits(8)}`, email: 'sales@sample.test' },
  operations: { name: 'Gita Maharjan', phoneNumber: `98${digits(8)}`, email: 'ops@sample.test' },
  finance: { name: 'Bikash Adhikari', phoneNumber: `98${digits(8)}`, email: 'finance@sample.test' },
})

export const sampleOutlets = (): OutletsFormInput => {
  const tid = () => `TID-${digits(6)}`
  return {
    branches: [
      {
        name: 'Kathmandu',
        contactNumber: '01-4412345',
        outlets: [
          { name: 'New Road', contactNumber: `98${digits(8)}`, terminals: `${tid()}, ${tid()}` },
          { name: 'Thamel', contactNumber: `98${digits(8)}`, terminals: tid() },
        ],
      },
      {
        name: 'Pokhara',
        contactNumber: '061-534567',
        outlets: [{ name: 'Lakeside', contactNumber: `98${digits(8)}`, terminals: '' }],
      },
    ],
  }
}

export const sampleBusiness = (): BusinessFormInput => ({
  businessType: 'private-limited',
  businessNature: 'retail',
})

/** The company account, plus one for the first outlet when outlets are saved */
export const sampleSettlement = (o: MerchantOnboarding): SettlementFormInput => {
  const firstOutlet = outletChoices(o)[0]
  const account = (name: string): AccountFormInput => ({
    bankName: 'Nabil Bank',
    accountName: name,
    accountNumber: `0${digits(12)}`,
    bankBranch: 'Kathmandu',
    cheque: null,
  })
  return {
    company: account(o.company.name),
    outletAccounts: firstOutlet
      ? [{ outletId: firstOutlet.id, ...account(`${o.company.name} outlet`) }]
      : [],
  }
}
