import { hasPendingRevisedOffer, planWithLoan } from './format'
import { isListedStatus, STAGE_LABELS, stageRef, statusOf } from './labels'
import { DEMO_MERCHANT, settlementOf } from './merchant'
import type {
  Application,
  ApplicationList,
  ApplicationListItem,
  Bank,
  Catalog,
  CloseReason,
  DeviceLabel,
  DownPaymentMode,
  EmiSales,
  ListedStatus,
  LoanSettlement,
  LoanSettlementList,
  LoanStats,
  LoanStatus,
  LoanSummary,
  NewApplication,
  PaymentOutcome,
  Plan,
  Product,
  Quote,
  Rules,
  ScheduleItem,
  SettlementRange,
  SettlementState,
  Stage,
} from './types'
import { bankMismatch, FIELD_NAMES, validateCustomer } from './validation'

/**
 * A stand-in for the LOS API that runs in the browser, so the whole loan process can be tried
 * before the dashboard is connected to LOS. Every function has the LOS client's name and returns
 * the LOS shape. Everything is made up and lives in memory: a reload starts again.
 *
 * Demo rules: the code the bank "sends" is shown on screen, the bank answers after a few seconds,
 * and an account number ending in 0 is rejected.
 */

/** An error the way the LOS API reports one: status, code, message and field errors */
export class LosError extends Error {
  readonly status: number
  readonly code: string
  readonly fields: Record<string, string>

  constructor(status: number, message: string, code: string, fields: Record<string, string> = {}) {
    super(message)
    this.name = 'LosError'
    this.status = status
    this.code = code
    this.fields = fields
  }
}

// --- Clock and delay (tests replace them) ----------------------------------------------------

let clock = () => Date.now()
let delayMs = 250

/** For tests: a fixed clock and no network delay */
export function configureSampleLos(options: { now?: () => number; delayMs?: number }) {
  if (options.now) clock = options.now
  if (options.delayMs !== undefined) delayMs = options.delayMs
}

/** Like a network call: the answer is read after the wait, so calls finish in the order made */
const respond = <T>(work: () => T) =>
  new Promise<T>((resolve, reject) => {
    setTimeout(() => {
      try {
        resolve(work())
      } catch (error) {
        reject(error instanceof Error ? error : new Error(String(error)))
      }
    }, delayMs)
  })

const iso = (ms: number) => new Date(ms).toISOString()
const SECOND = 1000
const MINUTE = 60 * SECOND
const DAY = 24 * 60 * MINUTE

/** How long the demo bank takes to decide, and to book the loan */
export const BANK_DELAY_MS = 3 * SECOND
const OTP_RESEND_WAIT_MS = 30 * SECOND
const OTP_VALID_MS = 5 * MINUTE
const OFFER_VALID_MS = DAY

// --- Catalog -----------------------------------------------------------------------------------

const RULES: Rules = {
  /** Cash + mobile banking: any split, as long as at least Rs 1 is paid from the mobile app */
  minQrPaisa: 100,
  /** Full cash: Rs 100 is paid by QR from the customer's own account to verify it, the rest in cash */
  verifyPaisa: 10_000,
  qrExpirySec: 300,
  otpLength: 6,
}

/**
 * Demo rule: the Apple iPhone 16 always gets a partial approval. The bank approves a loan of
 * Rs 1,00,000 instead of the one asked for, and the store accepts or declines the revised offer.
 */
/** The stage label while a revised offer waits for the store */
const REVISED_OFFER_LABEL = 'Revised offer, waiting for the store'

const PARTIAL_APPROVAL = { productId: 'ip-16', loanPaisa: 10_000_000 }

/** Why a rejected application is closed, kindly worded (the store reads it to the customer) */
const NOT_ELIGIBLE_TEXT = 'The bank isn’t able to offer a loan at the moment.'

/**
 * Demo rule: an account number ending in 0 is found not eligible, so the "not eligible" screens
 * and "Try another bank" can be shown. Every other account number is eligible.
 */
/**
 * The partner banks LOS UAT lists (GET /api/v1/banks on 24 Nov: same ids, codes and names), so
 * the sample history and the bank dropdown match. NIC Asia is in LOS's list but isn't a partner,
 * so it's left out. They carry no lending rules yet: LOS doesn't send any.
 */
const BANKS: Bank[] = [
  { id: 'BANK001', code: 'SIDDNPKA', name: 'Siddhartha Bank', shortName: 'SB' },
  { id: 'BANK003', code: 'NABILNPKA', name: 'Nabil Bank Limited', shortName: 'NBL' },
  { id: 'BANK005', code: 'MALANPKA', name: 'Mahalaxmi Bank', shortName: 'MB' },
  { id: 'BANK006', code: 'SCBLNPKA', name: 'Standard Chartered Bank', shortName: 'SCB' },
].map((b) => ({ ...b, isMock: true, tenures: [], minLoanPaisa: null, maxLoanPaisa: null }))

const CATEGORIES = [
  { slug: 'mobiles', name: 'Mobile phones' },
  { slug: 'tv', name: 'Televisions' },
  { slug: 'appliances', name: 'Home appliances' },
]

// The EMI counts on offer; each bank offers those within its range (see the Loans page)
const TENURES = [3, 6, 9, 12, 18]
const FINANCE_BPS = 8000

/** The bank finances a share of the price in whole rupees; installments are whole rupees too */
export function planFor(mrpPaisa: number, financeBps: number, tenure: number): Plan {
  const loanPaisa = Math.round((mrpPaisa * financeBps) / 10_000 / 100) * 100
  const emiPaisa = Math.floor(loanPaisa / tenure / 100) * 100
  return {
    tenure,
    loanPaisa,
    downPaymentPaisa: mrpPaisa - loanPaisa,
    emiPaisa,
    lastEmiPaisa: loanPaisa - emiPaisa * (tenure - 1),
  }
}

function product(
  id: string,
  name: string,
  brand: string,
  categorySlug: string,
  mrpRupees: number,
  model: string,
  specs: string[],
): Product {
  const mrpPaisa = mrpRupees * 100
  return {
    id,
    sku: id.toUpperCase(),
    name,
    brand,
    categorySlug,
    categoryName: CATEGORIES.find((c) => c.slug === categorySlug)?.name ?? categorySlug,
    mrpPaisa,
    financeBps: FINANCE_BPS,
    plans: TENURES.map((t) => planFor(mrpPaisa, FINANCE_BPS, t)),
    model,
    specs,
  }
}

const PRODUCTS: Product[] = [
  product('sm-a56', 'Samsung Galaxy A56 (8/256)', 'Samsung', 'mobiles', 69_999, 'SM-A566E', [
    '6.7" Super AMOLED, 120Hz',
    'Exynos 1580',
    '50MP OIS triple camera',
    '5,000 mAh, 45W charging',
    'IP67',
  ]),
  product('ip-16', 'Apple iPhone 16 (128 GB)', 'Apple', 'mobiles', 187_499, 'A3287', [
    '6.1" Super Retina XDR',
    'A18 chip',
    '48MP Fusion camera',
    'Camera Control',
    'USB-C',
  ]),
  product('rm-n14', 'Redmi Note 14 Pro (8/256)', 'Xiaomi', 'mobiles', 44_999, '24115RA8EG', [
    '6.67" 1.5K AMOLED, 120Hz',
    'Dimensity 7300-Ultra',
    '200MP OIS camera',
    '5,110 mAh, 45W charging',
    'IP68',
  ]),
  product('lg-55uhd', 'LG 55" UHD Smart TV', 'LG', 'tv', 112_499, '55UA8450PSA', [
    '4K UHD',
    'webOS 25',
    'α7 AI Processor Gen8',
    'HDR10 Pro',
    'AI Magic Remote',
  ]),
  product('sm-43fhd', 'Samsung 43" Full HD Smart TV', 'Samsung', 'tv', 52_999, 'UA43F5500FUXXL', [
    'Full HD (1920 × 1080)',
    'Smart TV',
    'HDR',
  ]),
  product(
    'wp-265',
    'Whirlpool 265 L Refrigerator',
    'Whirlpool',
    'appliances',
    78_124,
    'IF INV CNV 278',
    ['265 litres', 'Double door', 'Inverter compressor'],
  ),
  product('dk-15ac', 'Daikin 1.5 Ton Inverter AC', 'Daikin', 'appliances', 118_749, 'FTKL50UV16', [
    '1.5 Ton',
    'Inverter',
    'Copper condenser',
    'PM 2.5 filter',
  ]),
  product('lg-8wm', 'LG 8 kg Front Load Washer', 'LG', 'appliances', 89_999, 'FHM1408BDL', [
    '8 kg',
    'Fully automatic',
    'Front load',
    'Steam wash',
  ]),
]

const STORE = { id: DEMO_MERCHANT.id, code: DEMO_MERCHANT.code, name: DEMO_MERCHANT.name }

/** Phones have an IMEI; everything else a serial number */
const deviceLabelOf = (p: Product): DeviceLabel =>
  p.categorySlug === 'mobiles' ? 'IMEI Number' : 'Serial Number'

// --- Products: the store adds, edits and deletes them ------------------------------------------

/** What the store fills in to add or edit a product */
export interface ProductInput {
  name: string
  brand: string
  categorySlug: string
  mrpPaisa: number
  model?: string
  specs?: string[]
}

/** The seeded catalog, so "start again" brings it back */
const SEED_PRODUCTS = structuredClone(PRODUCTS)
let nextProductNo = 1

/** Checks the input the way the LOS API would (field errors in `fields`), then builds the product */
function productFrom(id: string, input: ProductInput): Product {
  const name = input.name.trim()
  const brand = input.brand.trim()
  const model = input.model?.trim() ?? ''
  const specs = (input.specs ?? []).map((s) => s.trim()).filter(Boolean)
  const fields: Record<string, string> = {}
  if (!name) fields.name = 'Enter the product name.'
  else if (PRODUCTS.some((p) => p.id !== id && p.name.toLowerCase() === name.toLowerCase())) {
    fields.name = 'A product with this name already exists.'
  }
  if (!brand) fields.brand = 'Enter the brand.'
  if (!CATEGORIES.some((c) => c.slug === input.categorySlug)) {
    fields.categorySlug = 'Choose a category.'
  }
  if (!Number.isInteger(input.mrpPaisa / 100) || input.mrpPaisa <= 0) {
    fields.mrpPaisa = 'Enter the MRP in whole rupees.'
  }
  if (Object.keys(fields).length > 0) {
    throw new LosError(422, 'Check the highlighted fields.', 'VALIDATION', fields)
  }
  const p = product(id, name, brand, input.categorySlug, input.mrpPaisa / 100, model, specs)
  return { ...p, model: model || undefined, specs: specs.length > 0 ? specs : undefined }
}

const CONSENT =
  'I apply for a 0% EMI loan from the bank named above for this purchase, agree to its terms, ' +
  'and allow the monthly installments to be debited from my account.'

/** Due dates every 30 days from the start, in AD */
function scheduleFor(plan: Plan, startMs: number): ScheduleItem[] {
  return Array.from({ length: plan.tenure }, (_, i) => ({
    seq: i + 1,
    dueDate: iso(startMs + (i + 1) * 30 * DAY).slice(0, 10),
    amountPaisa: i === plan.tenure - 1 ? plan.lastEmiPaisa : plan.emiPaisa,
  }))
}

// --- Store ---------------------------------------------------------------------------------------

/** One application as the sample server keeps it: the public shape plus private bits */
interface StoredApplication {
  app: Omit<Application, 'stageLabel' | 'status' | 'serverTime' | 'updatedAt'> & {
    updatedAt: number
  }
  accountNumber: string
  mobile: string
  otpCode: string
  /** When the bank answers (BANK_REVIEW) or finishes booking (BOOKING) */
  dueAt: number | null
}

let records = new Map<string, StoredApplication>()
let nextId = 1
// The running numbers each kind of number counts from, as in the demo
let nextApplicationNo = 1
let nextEligibilityNo = 240_600
let nextPreApprovalNo = 4170
let nextInvoiceNo = 2101

/** A date as yymmdd in Nepal Time, for the numbers below */
function ymd(ms: number) {
  const d = new Date(ms + (5 * 60 + 45) * MINUTE)
  const two = (n: number) => String(n).padStart(2, '0')
  return `${String(d.getUTCFullYear()).slice(2)}${two(d.getUTCMonth() + 1)}${two(d.getUTCDate())}`
}

/** Application No. (AP-…), Loan Eligibility No. (LA-…), Pre-Approval No. (PA-…), DOI No. (DOI-…) */
const numbers = {
  application: (ms: number) => `AP-${ymd(ms)}-${String(nextApplicationNo++).padStart(4, '0')}`,
  eligibility: () => `LA-${nextEligibilityNo++}`,
  preApproval: (ms: number) => `PA-${ymd(ms)}-${String(nextPreApprovalNo++).padStart(4, '0')}`,
  invoice: (ms: number) => `DOI-${ymd(ms)}-${String(nextInvoiceNo++).padStart(4, '0')}`,
}

const mask = {
  account: (n: string) => `•••• ${n.slice(-4)}`,
  mobile: (m: string) => `${m.slice(0, 2)}XXXXX${m.slice(-3)}`,
}

function otpCode() {
  return String(Math.floor(100_000 + Math.random() * 900_000))
}

function publicOf(r: StoredApplication): Application {
  const { app } = r
  return structuredClone({
    ...app,
    stageLabel: hasPendingRevisedOffer(app) ? REVISED_OFFER_LABEL : STAGE_LABELS[app.stage],
    status: statusOf(app),
    updatedAt: iso(app.updatedAt),
    serverTime: iso(clock()),
  })
}

function listItemOf(r: StoredApplication): ApplicationListItem {
  const { app } = r
  const product = PRODUCTS.find((p) => p.id === app.product.id)
  const numbersNow = {
    stage: app.stage,
    reference: app.reference,
    eligibilityNo: app.eligibilityNo ?? null,
    preApprovalNo: app.offer?.preApprovalNo ?? null,
    deliveryInvoiceNo: app.booking?.deliveryInvoiceNo ?? null,
  }
  return {
    id: app.id,
    reference: app.reference,
    createdAt: app.createdAt,
    stage: app.stage,
    stageLabel: hasPendingRevisedOffer(app) ? REVISED_OFFER_LABEL : STAGE_LABELS[app.stage],
    status: statusOf(app),
    productId: app.product.id,
    categoryName: product?.categoryName ?? '',
    brand: product?.brand ?? '',
    eligibilityNo: numbersNow.eligibilityNo,
    preApprovalNo: numbersNow.preApprovalNo,
    deliveryInvoiceNo: numbersNow.deliveryInvoiceNo,
    settledAt: app.settlement?.settledAt ?? null,
    ref: stageRef(numbersNow),
    storeName: app.store.name,
    productName: app.product.name,
    bank: { code: app.bank.code, name: app.bank.name, shortName: app.bank.shortName },
    accountName: app.customer.accountName,
    mobileMasked: app.customer.mobileMasked,
    tenure: app.plan.tenure,
    emiPaisa: app.plan.emiPaisa,
    loanPaisa: app.plan.loanPaisa,
    mrpPaisa: app.plan.mrpPaisa,
    loanOfferRef: app.offer?.loanOfferRef ?? null,
  }
}

function setStage(r: StoredApplication, stage: Stage) {
  r.app.stage = stage
  r.app.updatedAt = clock()
}

function close(
  r: StoredApplication,
  stage: 'REJECTED' | 'CANCELLED',
  reason: CloseReason,
  text: string,
) {
  setStage(r, stage)
  r.app.closeReason = reason
  r.app.closeReasonText = text
  r.dueAt = null
  if (r.app.qr && (r.app.qr.status === 'WAITING' || r.app.qr.status === 'SCANNED')) {
    r.app.qr.status = 'CANCELLED'
  }
}

/** Moves that happen with time, applied whenever an application is read (like the server) */
function advance(r: StoredApplication) {
  const now = clock()
  const { app } = r
  if (app.stage === 'BANK_REVIEW' && r.dueAt !== null && now >= r.dueAt) {
    if (r.accountNumber.endsWith('0')) {
      close(r, 'REJECTED', 'BANK_REJECTED', NOT_ELIGIBLE_TEXT)
      app.bankMessage = null
    } else {
      setStage(r, 'PRE_APPROVED')
      r.dueAt = null
      const partial =
        app.product.id === PARTIAL_APPROVAL.productId &&
        PARTIAL_APPROVAL.loanPaisa < app.plan.loanPaisa
      app.offer = {
        loanOfferRef: `LO-${app.bank.code}-${app.reference.slice(3)}`,
        preApprovalNo: numbers.preApproval(now),
        expiresAt: iso(now + OFFER_VALID_MS),
        decidedAt: iso(now),
        eligibleLoanPaisa: partial ? PARTIAL_APPROVAL.loanPaisa : null,
        revisedAcceptedAt: null,
      }
    }
  }
  if (app.stage === 'DOWN_PAYMENT_PENDING' && app.qr) {
    const open = app.qr.status === 'WAITING' || app.qr.status === 'SCANNED'
    if (open && now >= Date.parse(app.qr.expiresAt)) app.qr.status = 'EXPIRED'
  }
  if (app.stage === 'BOOKING' && r.dueAt !== null && now >= r.dueAt) {
    setStage(r, 'BOOKED')
    r.dueAt = null
    app.booking = {
      loanAccountNo: `${app.bank.code}-LN-${app.reference.slice(3)}`,
      bookedAt: iso(now),
      deliveryInvoiceNo: numbers.invoice(now),
    }
  }
}

function find(id: string) {
  const r = records.get(id)
  if (!r) throw new LosError(404, 'This application doesn’t exist.', 'NOT_FOUND')
  advance(r)
  return r
}

function expectStage(r: StoredApplication, ...stages: Stage[]) {
  if (!stages.includes(r.app.stage)) {
    throw new LosError(
      409,
      `This application has moved on (${STAGE_LABELS[r.app.stage].toLowerCase()}). The screen has been refreshed.`,
      'WRONG_STAGE',
    )
  }
}

function newQr(r: StoredApplication) {
  const dp = r.app.downPayment
  if (!dp) return
  const now = clock()
  r.app.qr = {
    qrRef: `QR-${r.app.reference.slice(3)}-${String(now).slice(-6)}`,
    purpose: dp.mode === 'CASH' ? 'ACCOUNT_VERIFICATION' : 'DOWN_PAYMENT',
    amountPaisa: dp.qrPaisa,
    status: 'WAITING',
    expiresAt: iso(now + RULES.qrExpirySec * SECOND),
    scannedAt: null,
    paidAt: null,
    failureReason: null,
    failureText: null,
  }
}

function create(input: NewApplication, createdAtMs: number): StoredApplication {
  const errors = validateCustomer(input)
  const fieldErrors = Object.fromEntries(Object.entries(errors).filter(([, v]) => v))
  if (Object.keys(fieldErrors).length) {
    const names = Object.keys(fieldErrors).map((k) => FIELD_NAMES[k as keyof typeof FIELD_NAMES])
    throw new LosError(400, `Check the ${names.join(', ')}.`, 'VALIDATION', fieldErrors)
  }
  const p = PRODUCTS.find((x) => x.id === input.productId)
  if (!p || !TENURES.includes(input.tenure)) {
    throw new LosError(400, 'Choose a product and plan.', 'VALIDATION')
  }
  // The plan is worked out on the price after any discount, as on the Loans page
  const discountPaisa = input.discountPaisa ?? 0
  if (!Number.isInteger(discountPaisa) || discountPaisa < 0 || discountPaisa >= p.mrpPaisa) {
    throw new LosError(400, 'Enter a discount less than the MRP.', 'VALIDATION', {
      discount: 'Enter a discount less than the MRP.',
    })
  }
  const plan = planFor(p.mrpPaisa - discountPaisa, p.financeBps, input.tenure)
  const bank =
    BANKS.find((b) => b.id === input.bankId) ??
    (input.bank && {
      id: input.bank.id,
      code: input.bank.code,
      name: input.bank.name,
      shortName: input.bank.name
        .split(/\s+/)
        .map((w) => w[0])
        .join('')
        .slice(0, 3)
        .toUpperCase(),
      // A real bank from LOS's list, but this is the demo journey: the code shows on screen
      // and the payment can be simulated, as with the sample banks
      isMock: true,
    })
  if (!bank) throw new LosError(400, 'Choose a bank.', 'VALIDATION', { bankId: 'Choose a bank.' })
  const unfit = bankMismatch(bank, plan)
  if (unfit) throw new LosError(400, unfit, 'BANK_RULES', { bankId: unfit })

  const id = `sample-${nextId++}`
  const reference = numbers.application(createdAtMs)
  const code = otpCode()
  const record: StoredApplication = {
    accountNumber: input.accountNumber,
    mobile: input.mobile,
    otpCode: code,
    dueAt: null,
    app: {
      id,
      reference,
      stage: 'OTP_SENT',
      closeReason: null,
      closeReasonText: null,
      bankMessage: null,
      createdAt: iso(createdAtMs),
      updatedAt: createdAtMs,
      store: STORE,
      product: { id: p.id, name: p.name, deviceLabel: deviceLabelOf(p) },
      eligibilityNo: null,
      bank,
      customer: {
        accountName: input.accountName.trim(),
        accountNoMasked: mask.account(input.accountNumber),
        mobileMasked: mask.mobile(input.mobile),
      },
      plan: { ...plan, mrpPaisa: p.mrpPaisa, financeBps: p.financeBps, discountPaisa },
      instalments: scheduleFor(plan, createdAtMs),
      otp: {
        length: RULES.otpLength,
        sentAt: iso(createdAtMs),
        resendAvailableAt: iso(createdAtMs + OTP_RESEND_WAIT_MS),
        resendsLeft: 2,
        attemptsLeft: 3,
        expiresAt: iso(createdAtMs + OTP_VALID_MS),
        demoCode: bank.isMock ? code : null,
      },
      consent: { text: CONSENT, givenAt: null },
      offer: null,
      downPayment: null,
      qr: null,
      booking: null,
      device: null,
      settlement: null,
      rules: RULES,
      mockTools: bank.isMock,
    },
  }
  records.set(id, record)
  return record
}

// --- Seed data -----------------------------------------------------------------------------------

/** Finished and part-way applications over the last 30 days, so every screen has something */
function seed() {
  records = new Map()
  nextId = 1
  nextApplicationNo = 1
  nextEligibilityNo = 240_600
  nextPreApprovalNo = 4170
  nextInvoiceNo = 2101
  const now = clock()
  const people: [string, string, string][] = [
    ['Sita Sharma', '00115161234', '9841234521'],
    ['Ram Bahadur Thapa', '00228374651', '9851023344'],
    ['Anita Gurung', '01937465821', '9803456712'],
    ['Bikash Rai', '00563728190', '9812345670'],
    ['Pooja Shrestha', '00987123451', '9846677889'],
    ['Suman Karki', '00456123789', '9861122334'],
    ['Gita Adhikari', '00321654987', '9845566778'],
    ['Hari Prasad Joshi', '00741852963', '9818899001'],
    ['Kabita Magar', '00852963741', '9849988776'],
    ['Nabin Tamang', '00369258147', '9807766554'],
    ['Sarita Poudel', '00147258369', '9865544332'],
    ['Dipesh Bhandari', '00258369147', '9842211009'],
    ['Manisha KC', '00963852741', '9851234098'],
    ['Rajesh Maharjan', '00159357246', '9841098765'],
  ]
  const plan: [string, number, string, Stage, number][] = [
    // product, tenure, bank, final stage, minutes ago
    ['sm-a56', 12, 'BANK001', 'BOOKED', 40],
    ['lg-55uhd', 6, 'BANK005', 'BOOKED', 95],
    ['wp-265', 9, 'BANK003', 'BOOKED', 60 * 26],
    ['ip-16', 12, 'BANK006', 'REJECTED', 60 * 27],
    ['dk-15ac', 6, 'BANK001', 'CANCELLED', 60 * 50],
    ['rm-n14', 3, 'BANK005', 'BOOKED', 60 * 24 * 4],
    ['sm-43fhd', 6, 'BANK003', 'BOOKED', 60 * 24 * 7],
    ['lg-8wm', 12, 'BANK006', 'BOOKED', 60 * 24 * 11],
    ['sm-a56', 6, 'BANK001', 'REJECTED', 60 * 24 * 15],
    ['wp-265', 12, 'BANK005', 'BOOKED', 60 * 24 * 21],
    ['lg-55uhd', 12, 'BANK003', 'PRE_APPROVED', 25],
    ['rm-n14', 6, 'BANK006', 'OTP_SENT', 4],
    ['dk-15ac', 9, 'BANK001', 'PRE_APPROVED', 180],
    ['lg-8wm', 12, 'BANK005', 'BOOKED', 60 * 24 * 13],
  ]
  plan.forEach(([productId, tenure, bankId, stage, minutesAgo], i) => {
    const person = people[i]
    if (!person) return
    const [accountName, accountNumber, mobile] = person
    const at = now - minutesAgo * MINUTE
    const r = create({ productId, tenure, bankId, accountName, accountNumber, mobile }, at)
    const { app } = r
    if (stage === 'OTP_SENT') return
    app.consent.givenAt = iso(at + MINUTE)
    app.otp = null
    app.eligibilityNo = numbers.eligibility()
    if (stage === 'REJECTED') {
      close(r, 'REJECTED', 'BANK_REJECTED', NOT_ELIGIBLE_TEXT)
      app.bankMessage = null
      app.updatedAt = at + 2 * MINUTE
      return
    }
    if (stage === 'CANCELLED') {
      close(r, 'CANCELLED', 'CANCELLED_BY_STORE', 'The store cancelled the application.')
      app.updatedAt = at + 3 * MINUTE
      return
    }
    app.offer = {
      loanOfferRef: `LO-${app.bank.code}-${app.reference.slice(3)}`,
      preApprovalNo: numbers.preApproval(at + 2 * MINUTE),
      expiresAt: iso(stage === 'PRE_APPROVED' ? now + OFFER_VALID_MS : at + OFFER_VALID_MS),
      decidedAt: iso(at + 2 * MINUTE),
    }
    if (stage === 'PRE_APPROVED') {
      setStage(r, 'PRE_APPROVED')
      return
    }
    app.downPayment = {
      mode: 'QR',
      cashPaisa: 0,
      qrPaisa: app.plan.downPaymentPaisa,
      qrPaidAt: iso(at + 5 * MINUTE),
      cashReceiptNo: null,
      cashConfirmedAt: null,
    }
    // The item the store verified with the down payment
    app.device =
      app.product.deviceLabel === 'Serial Number'
        ? {
            imei: `${app.product.id.replace(/-/g, '').toUpperCase()}${731_045 + i * 977}`,
            label: 'Serial Number',
          }
        : { imei: sampleImei(i), label: 'IMEI Number' }
    app.booking = {
      loanAccountNo: `${app.bank.code}-LN-${app.reference.slice(3)}`,
      bookedAt: iso(at + 6 * MINUTE),
      deliveryInvoiceNo: numbers.invoice(at + 6 * MINUTE),
    }
    app.stage = 'BOOKED'
    app.updatedAt = at + 6 * MINUTE
    // Loans from a few days ago are already settled; the latest ones wait for their VAT bill
    if (minutesAgo >= 60 * 24 * 4) {
      app.settlement = {
        settledAt: iso(at + 2 * DAY),
        billFileName: `VAT-bill-${app.reference}.pdf`,
        doiFileName: `Signed-DOI-${app.booking.deliveryInvoiceNo ?? app.reference}.pdf`,
      }
    }
  })
}

/** A made-up but well-formed IMEI (15 digits, Luhn check digit) for a seeded handset */
function sampleImei(n: number) {
  const body = `35${String(4_120_093_100 + n * 7_919).padStart(12, '0')}`.slice(0, 14)
  let sum = 0
  for (let i = 0; i < 14; i++) {
    let d = Number(body[13 - i])
    if (i % 2 === 0) d = d * 2 > 9 ? d * 2 - 9 : d * 2
    sum += d
  }
  return `${body}${(10 - (sum % 10)) % 10}`
}

/** For tests and "start again": a fresh set of sample applications */
export function resetSampleLos() {
  PRODUCTS.splice(0, PRODUCTS.length, ...structuredClone(SEED_PRODUCTS))
  nextProductNo = 1
  seed()
}

seed()

// --- Reports -------------------------------------------------------------------------------------

function statsSince(fromMs: number): LoanStats {
  const stats: LoanStats = {
    started: 0,
    inProgress: 0,
    booked: 0,
    rejected: 0,
    cancelled: 0,
    bookedLoanPaisa: 0,
    bookedSalesPaisa: 0,
  }
  for (const r of records.values()) {
    if (Date.parse(r.app.createdAt) < fromMs) continue
    advance(r)
    const status = statusOf(r.app)
    stats.started++
    if (status === 'DRAFT' || status === 'PRE_APPROVED') stats.inProgress++
    if (status === 'APPROVED' || status === 'SETTLED') {
      stats.booked++
      stats.bookedLoanPaisa += r.app.plan.loanPaisa
      stats.bookedSalesPaisa += priceOf(r.app.plan)
    }
    if (status === 'REJECTED') stats.rejected++
    if (status === 'CANCELLED') stats.cancelled++
  }
  return stats
}

/** What the customer pays for the item: the MRP less any discount */
const priceOf = (plan: { mrpPaisa: number; discountPaisa?: number | null }) =>
  plan.mrpPaisa - (plan.discountPaisa ?? 0)

/** Midnight today in Nepal Time (UTC+5:45), as the LOS reports count days */
function startOfNepalDay(ms: number) {
  const offset = (5 * 60 + 45) * MINUTE
  return Math.floor((ms + offset) / DAY) * DAY - offset
}

const settlementStateOf = (r: StoredApplication): SettlementState =>
  r.app.settlement ? 'SETTLED' : 'PENDING'

const newestFirst = (a: StoredApplication, b: StoredApplication) =>
  b.app.createdAt.localeCompare(a.app.createdAt)

/** The period's start and end (end exclusive), counted in Nepal days like the reports */
export function settlementPeriod(range: SettlementRange, nowMs: number): [number, number] {
  const today = startOfNepalDay(nowMs)
  switch (range) {
    case 'today':
      return [today, Infinity]
    case 'yesterday':
      return [today - DAY, today]
    case '7d':
      return [today - 6 * DAY, Infinity]
    case '15d':
      return [today - 14 * DAY, Infinity]
    case '30d':
      return [today - 29 * DAY, Infinity]
    case 'month': {
      // The 1st of this month at midnight, Nepal Time
      const offset = (5 * 60 + 45) * MINUTE
      const local = new Date(nowMs + offset)
      return [Date.UTC(local.getUTCFullYear(), local.getUTCMonth(), 1) - offset, Infinity]
    }
  }
}

// --- The API -------------------------------------------------------------------------------------

/** What the application list can be narrowed by, as in the demo's report */
export interface ApplicationFilters {
  q?: string
  status?: LoanStatus
  category?: string
  brand?: string
  productId?: string
  tenure?: number
  bankId?: string
  /** Started on or after this day, YYYY-MM-DD in Nepal Time */
  from?: string
  /** Started on or before this day, YYYY-MM-DD in Nepal Time */
  to?: string
  page?: number
  pageSize?: number
}

/** Midnight at the start of a YYYY-MM-DD day in Nepal Time */
const nepalDayStart = (day: string) => Date.parse(`${day}T00:00:00+05:45`)

export const sampleLos = {
  catalog: (): Promise<Catalog> =>
    respond(() =>
      structuredClone({
        categories: CATEGORIES,
        brands: [...new Set(PRODUCTS.map((p) => p.brand))].sort(),
        products: PRODUCTS,
        banks: BANKS,
        rules: RULES,
      }),
    ),

  createProduct: (input: ProductInput): Promise<Product> =>
    respond(() => {
      const p = productFrom(`p-${nextProductNo}`, input)
      nextProductNo += 1
      PRODUCTS.push(p)
      return structuredClone(p)
    }),

  updateProduct: (id: string, input: ProductInput): Promise<Product> =>
    respond(() => {
      const i = PRODUCTS.findIndex((p) => p.id === id)
      if (i < 0) throw new LosError(404, 'This product doesn’t exist.', 'NOT_FOUND')
      const p = productFrom(id, input)
      PRODUCTS[i] = p
      return structuredClone(p)
    }),

  deleteProduct: (id: string): Promise<void> =>
    respond(() => {
      const i = PRODUCTS.findIndex((p) => p.id === id)
      if (i < 0) throw new LosError(404, 'This product doesn’t exist.', 'NOT_FOUND')
      if ([...records.values()].some((r) => r.app.product.id === id)) {
        throw new LosError(
          409,
          'This product has loan applications, so it can’t be deleted.',
          'PRODUCT_IN_USE',
        )
      }
      PRODUCTS.splice(i, 1)
    }),

  quote: (productId: string, tenure: number): Promise<Quote> =>
    respond(() => {
      const p = PRODUCTS.find((x) => x.id === productId)
      const plan = p?.plans.find((x) => x.tenure === tenure)
      if (!p || !plan) throw new LosError(404, 'This plan isn’t available.', 'NOT_FOUND')
      return {
        productId,
        mrpPaisa: p.mrpPaisa,
        financeBps: p.financeBps,
        plan,
        schedule: scheduleFor(plan, clock()),
      }
    }),

  createApplication: (input: NewApplication): Promise<Application> =>
    respond(() => publicOf(create(input, clock()))),

  getApplication: (id: string): Promise<Application> => respond(() => publicOf(find(id))),

  resendOtp: (id: string): Promise<Application> =>
    respond(() => {
      const r = find(id)
      expectStage(r, 'OTP_SENT')
      const otp = r.app.otp
      const now = clock()
      if (!otp || otp.resendsLeft <= 0) {
        throw new LosError(409, 'The code can’t be sent again.', 'OTP_RESEND_LIMIT')
      }
      if (now < Date.parse(otp.resendAvailableAt)) {
        throw new LosError(429, 'Wait a little before sending the code again.', 'OTP_TOO_SOON')
      }
      r.otpCode = otpCode()
      otp.resendsLeft--
      otp.attemptsLeft = 3
      otp.sentAt = iso(now)
      otp.resendAvailableAt = iso(now + OTP_RESEND_WAIT_MS)
      otp.expiresAt = iso(now + OTP_VALID_MS)
      otp.demoCode = r.app.mockTools ? r.otpCode : null
      r.app.updatedAt = now
      return publicOf(r)
    }),

  verifyOtp: (id: string, code: string): Promise<Application> =>
    respond(() => {
      const r = find(id)
      expectStage(r, 'OTP_SENT')
      const otp = r.app.otp
      const now = clock()
      if (!otp) throw new LosError(409, 'No code was sent.', 'WRONG_STAGE')
      if (now >= Date.parse(otp.expiresAt)) {
        throw new LosError(410, 'The code has expired. Send a new code.', 'OTP_EXPIRED')
      }
      if (code !== r.otpCode) {
        otp.attemptsLeft--
        if (otp.attemptsLeft <= 0) {
          close(
            r,
            'CANCELLED',
            'OTP_ATTEMPTS',
            'The code was entered wrongly too many times, so the application was closed.',
          )
          throw new LosError(
            409,
            'Wrong code entered too many times. The application is closed.',
            'OTP_LOCKED',
          )
        }
        throw new LosError(
          400,
          `That code isn’t right. ${otp.attemptsLeft} ${otp.attemptsLeft === 1 ? 'try' : 'tries'} left.`,
          'OTP_WRONG',
        )
      }
      r.app.consent.givenAt = iso(now)
      r.app.otp = null
      r.app.eligibilityNo = numbers.eligibility()
      setStage(r, 'BANK_REVIEW')
      r.dueAt = now + BANK_DELAY_MS
      return publicOf(r)
    }),

  chooseDownPayment: (
    id: string,
    mode: DownPaymentMode,
    cashPaisa?: number,
    device?: { label: DeviceLabel; value: string } | null,
  ) =>
    respond((): Application => {
      const r = find(id)
      expectStage(r, 'PRE_APPROVED')
      const dp = r.app.plan.downPaymentPaisa
      let cash = 0
      if (mode === 'CASH') cash = dp - RULES.verifyPaisa
      if (mode === 'CASH_AND_QR') {
        const max = dp - RULES.minQrPaisa
        if (cashPaisa === undefined || !Number.isInteger(cashPaisa) || cashPaisa < 100) {
          throw new LosError(400, 'Enter at least Rs. 1.00 in cash.', 'VALIDATION')
        }
        if (cashPaisa > max) {
          throw new LosError(
            400,
            'Leave at least Rs. 1.00 to pay from the mobile app.',
            'VALIDATION',
          )
        }
        cash = cashPaisa
      }
      r.app.downPayment = {
        mode,
        cashPaisa: cash,
        qrPaisa: dp - cash,
        qrPaidAt: null,
        cashReceiptNo: null,
        cashConfirmedAt: null,
      }
      // Recorded only when the store entered and verified it
      if (device?.value.trim()) r.app.device = { imei: device.value.trim(), label: device.label }
      newQr(r)
      setStage(r, 'DOWN_PAYMENT_PENDING')
      return publicOf(r)
    }),

  /** The store accepts a partial approval: the loan becomes the approved one, the down payment grows */
  acceptRevisedOffer: (id: string): Promise<Application> =>
    respond(() => {
      const r = find(id)
      expectStage(r, 'PRE_APPROVED')
      const { app } = r
      const eligible = app.offer?.eligibleLoanPaisa
      if (!app.offer || eligible == null || !hasPendingRevisedOffer(app)) {
        throw new LosError(409, 'There’s no revised offer to accept.', 'NO_REVISED_OFFER')
      }
      const now = clock()
      const plan = planWithLoan(app.plan.mrpPaisa, eligible, app.plan.tenure)
      app.plan = {
        ...app.plan,
        ...plan,
        financeBps: Math.round((plan.loanPaisa / app.plan.mrpPaisa) * 10_000),
      }
      app.instalments = scheduleFor(app.plan, now)
      app.offer.revisedAcceptedAt = iso(now)
      app.updatedAt = now
      return publicOf(r)
    }),

  changeDownPayment: (id: string): Promise<Application> =>
    respond(() => {
      const r = find(id)
      expectStage(r, 'DOWN_PAYMENT_PENDING')
      if (r.app.qr?.status === 'PAID') {
        throw new LosError(409, 'The QR is already paid.', 'QR_PAID')
      }
      if (r.app.qr) r.app.qr.status = 'CANCELLED'
      r.app.downPayment = null
      r.app.qr = null
      setStage(r, 'PRE_APPROVED')
      return publicOf(r)
    }),

  newQr: (id: string): Promise<Application> =>
    respond(() => {
      const r = find(id)
      expectStage(r, 'DOWN_PAYMENT_PENDING')
      const qr = r.app.qr
      const live =
        qr &&
        (qr.status === 'WAITING' || qr.status === 'SCANNED') &&
        clock() < Date.parse(qr.expiresAt)
      if (qr?.status === 'PAID') throw new LosError(409, 'The QR is already paid.', 'QR_PAID')
      if (live) throw new LosError(409, 'The current QR can still be used.', 'QR_LIVE')
      newQr(r)
      r.app.updatedAt = clock()
      return publicOf(r)
    }),

  simulatePayment: (id: string, outcome: PaymentOutcome): Promise<Application> =>
    respond(() => {
      const r = find(id)
      expectStage(r, 'DOWN_PAYMENT_PENDING')
      const qr = r.app.qr
      const dp = r.app.downPayment
      if (!qr || !dp || !(qr.status === 'WAITING' || qr.status === 'SCANNED')) {
        throw new LosError(409, 'This QR can’t be paid any more.', 'QR_CLOSED')
      }
      const now = clock()
      if (outcome === 'SCANNED') {
        qr.status = 'SCANNED'
        qr.scannedAt = iso(now)
      } else if (outcome === 'PAID') {
        qr.status = 'PAID'
        qr.paidAt = iso(now)
        dp.qrPaidAt = iso(now)
        if (dp.cashPaisa > 0) {
          setStage(r, 'CASH_PENDING')
        } else {
          setStage(r, 'BOOKING')
          r.dueAt = now + BANK_DELAY_MS
        }
      } else {
        qr.status = 'FAILED'
        qr.failureReason = outcome === 'PAID_OTHER_ACCOUNT' ? 'OTHER_ACCOUNT' : 'FAILED'
        qr.failureText =
          outcome === 'PAID_OTHER_ACCOUNT'
            ? `The payment came from another account, so it will be refunded. Create a new QR and pay from account ${r.app.customer.accountNoMasked}.`
            : 'The payment didn’t go through. Create a new QR and try again.'
      }
      r.app.updatedAt = now
      return publicOf(r)
    }),

  confirmCash: (id: string, receiptNo: string): Promise<Application> =>
    respond(() => {
      const r = find(id)
      expectStage(r, 'CASH_PENDING')
      const dp = r.app.downPayment
      if (!dp) throw new LosError(409, 'No down payment was chosen.', 'WRONG_STAGE')
      if (!receiptNo.trim()) {
        throw new LosError(400, 'Enter the cash receipt number.', 'VALIDATION', {
          receiptNo: 'Enter the cash receipt number.',
        })
      }
      const now = clock()
      dp.cashReceiptNo = receiptNo.trim()
      dp.cashConfirmedAt = iso(now)
      setStage(r, 'BOOKING')
      r.dueAt = now + BANK_DELAY_MS
      return publicOf(r)
    }),

  cancel: (
    id: string,
    reason: 'CANCELLED_BY_STORE' | 'EDITED_BY_STORE' = 'CANCELLED_BY_STORE',
  ): Promise<Application> =>
    respond(() => {
      const r = find(id)
      expectStage(
        r,
        'OTP_SENT',
        'BANK_REVIEW',
        'PRE_APPROVED',
        'DOWN_PAYMENT_PENDING',
        'CASH_PENDING',
      )
      close(
        r,
        'CANCELLED',
        reason,
        reason === 'EDITED_BY_STORE'
          ? 'The store changed the details and started again.'
          : 'The store cancelled the application.',
      )
      return publicOf(r)
    }),

  /**
   * The store settles a booked loan by uploading the signed Delivery Order Invoice and its VAT
   * bill, as in the demo. Demo only: just the files' names are kept.
   */
  settle: (
    id: string,
    files: { doiFileName: string; billFileName: string },
  ): Promise<Application> =>
    respond(() => {
      const r = find(id)
      expectStage(r, 'BOOKED')
      if (r.app.settlement) {
        throw new LosError(409, 'This loan is already settled.', 'ALREADY_SETTLED')
      }
      const doi = files.doiFileName.trim()
      const bill = files.billFileName.trim()
      if (!doi) {
        throw new LosError(
          400,
          'Upload the signed delivery order invoice to settle.',
          'DOI_REQUIRED',
        )
      }
      if (!bill) throw new LosError(400, 'Upload the VAT bill to settle.', 'BILL_REQUIRED')
      r.app.settlement = { settledAt: iso(clock()), doiFileName: doi, billFileName: bill }
      r.app.updatedAt = clock()
      return publicOf(r)
    }),

  listApplications: (params: ApplicationFilters): Promise<ApplicationList> =>
    respond(() => {
      const q = params.q?.trim().toLowerCase() ?? ''
      const page = Math.max(1, params.page ?? 1)
      const pageSize = Math.min(100, Math.max(1, params.pageSize ?? 20))
      for (const r of records.values()) advance(r)
      const matching = [...records.values()]
        // Not eligible, cancelled and settled applications aren't listed
        .filter((r) => isListedStatus(statusOf(r.app)))
        .filter((r) => {
          const product = PRODUCTS.find((p) => p.id === r.app.product.id)
          return (
            (!params.category || product?.categorySlug === params.category) &&
            (!params.brand || product?.brand === params.brand) &&
            (!params.productId || r.app.product.id === params.productId) &&
            (!params.tenure || r.app.plan.tenure === params.tenure) &&
            (!params.bankId || r.app.bank.id === params.bankId)
          )
        })
        .filter((r) => {
          const started = Date.parse(r.app.createdAt)
          return (
            (!params.from || started >= nepalDayStart(params.from)) &&
            (!params.to || started < nepalDayStart(params.to) + DAY)
          )
        })
        .filter((r) => {
          if (!q) return true
          const { app } = r
          return [
            app.reference,
            app.eligibilityNo,
            app.offer?.preApprovalNo,
            app.booking?.deliveryInvoiceNo,
            app.booking?.loanAccountNo,
            app.product.name,
            app.customer.accountName,
            app.bank.name,
            app.bank.code,
            r.mobile,
          ].some((v) => v?.toLowerCase().includes(q))
        })
      // Counts for the status filter, before the status itself is applied
      const counts: ApplicationList['counts'] = {
        ALL: matching.length,
        DRAFT: 0,
        PRE_APPROVED: 0,
        APPROVED: 0,
      }
      for (const r of matching) counts[statusOf(r.app) as ListedStatus]++
      const rows = matching
        .filter((r) => !params.status || statusOf(r.app) === params.status)
        .sort(newestFirst)
      return {
        items: rows.slice((page - 1) * pageSize, page * pageSize).map(listItemOf),
        total: rows.length,
        counts,
        page,
        pageSize,
      }
    }),

  /** Approved loans only (booked), by when they were booked, newest first */
  listSettlements: (params: {
    range?: SettlementRange
    bank?: string
    state?: SettlementState
    page?: number
    pageSize?: number
  }): Promise<LoanSettlementList> =>
    respond(() => {
      const [from, to] = settlementPeriod(params.range ?? '30d', clock())
      const page = Math.max(1, params.page ?? 1)
      const pageSize = Math.min(100, Math.max(1, params.pageSize ?? 10))
      for (const r of records.values()) advance(r)
      const rows = [...records.values()]
        .filter((r) => r.app.stage === 'BOOKED' && r.app.booking?.bookedAt)
        .filter((r) => !params.bank || r.app.bank.code === params.bank)
        .filter((r) => !params.state || settlementStateOf(r) === params.state)
        .map((r) => ({ r, at: Date.parse(r.app.booking?.bookedAt ?? '') }))
        .filter(({ at }) => at >= from && at < to)
        .sort((a, b) => b.at - a.at)
      return {
        items: rows.slice((page - 1) * pageSize, page * pageSize).map(({ r }): LoanSettlement => {
          const money = settlementOf(r.app.plan.loanPaisa, r.app.downPayment?.qrPaisa ?? 0)
          return {
            ...listItemOf(r),
            approvedAt: r.app.booking?.bookedAt ?? '',
            loanAccountNo: r.app.booking?.loanAccountNo ?? null,
            downPaymentPaisa: r.app.plan.downPaymentPaisa,
            settlementState: settlementStateOf(r),
            billFileName: r.app.settlement?.billFileName ?? null,
            doiFileName: r.app.settlement?.doiFileName ?? null,
            qrPaisa: money.qrPaisa,
            serviceFeePaisa: money.serviceFeePaisa,
            vatPaisa: money.vatPaisa,
            settlementPaisa: money.settlementPaisa,
          }
        }),
        total: rows.length,
        totalLoanPaisa: rows.reduce((sum, { r }) => sum + r.app.plan.loanPaisa, 0),
        totalSettlementPaisa: rows.reduce(
          (sum, { r }) =>
            sum +
            settlementOf(r.app.plan.loanPaisa, r.app.downPayment?.qrPaisa ?? 0).settlementPaisa,
          0,
        ),
        page,
        pageSize,
      }
    }),

  /** Booked loans and their sales in each Digital Lending settlement period */
  emiSales: (ranges: readonly SettlementRange[]): Promise<EmiSales[]> =>
    respond(() => {
      const now = clock()
      for (const r of records.values()) advance(r)
      const booked = [...records.values()].filter(
        (r) => r.app.stage === 'BOOKED' && r.app.booking?.bookedAt,
      )
      return ranges.map((range) => {
        const [from, to] = settlementPeriod(range, now)
        const inPeriod = booked.filter((r) => {
          const at = Date.parse(r.app.booking?.bookedAt ?? '')
          return at >= from && at < to
        })
        return {
          range,
          count: inPeriod.length,
          salesPaisa: inPeriod.reduce((sum, r) => sum + priceOf(r.app.plan), 0),
        }
      })
    }),

  summary: (): Promise<LoanSummary> =>
    respond(() => {
      const now = clock()
      for (const r of records.values()) advance(r)
      // Booked, and the bank hasn't settled it to the store yet
      const due = [...records.values()].filter((r) => r.app.stage === 'BOOKED' && !r.app.settlement)
      const bookedTimes = due.map((r) => r.app.booking?.bookedAt).filter((t) => t != null)
      return {
        today: statsSince(startOfNepalDay(now)),
        settlementDue: {
          count: due.length,
          loanPaisa: due.reduce((sum, r) => sum + r.app.plan.loanPaisa, 0),
          settlementPaisa: due.reduce(
            (sum, r) =>
              sum +
              settlementOf(r.app.plan.loanPaisa, r.app.downPayment?.qrPaisa ?? 0).settlementPaisa,
            0,
          ),
          oldestBookedAt: bookedTimes.length > 0 ? bookedTimes.sort()[0]! : null,
        },
        recent: [...records.values()]
          .filter((r) => isListedStatus(statusOf(r.app)))
          .sort(newestFirst)
          .slice(0, 5)
          .map(listItemOf),
      }
    }),
}
