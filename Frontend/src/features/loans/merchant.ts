/**
 * The store running the demo, with what the Delivery Order Invoice and the settle page show: its
 * TPIN and the account the bank settles into. Frontend constants until the merchant's own details
 * come from our backend.
 */
export const DEMO_MERCHANT = {
  id: 'store-demo',
  code: 'ST-001',
  name: 'Example Electronics',
  address: 'New Road, Kathmandu',
  phone: '9801234567',
  tpin: '609812345',
  /** The bank is one of the banks fetched from LOS (the settle page shows it from that list) */
  settlementAccount: {
    bankCode: 'SIDDNPKA',
    bankName: 'Siddhartha Bank',
    accountName: 'Example Electronics',
    accountNumber: '0101017501234',
    branch: 'New Road',
  },
} as const

/** OneBNPL's service fee, in basis points of the EMI loan amount (1000 = 10%) */
export const SERVICE_FEE_BPS = 1000
/** VAT on the service fee, in basis points (1300 = 13%) */
export const VAT_BPS = 1300

/**
 * What the bank pays the store for a booked loan, as in the demo: the loan plus the down payment
 * paid by QR, less OneBNPL's service fee and the VAT on it. Cash was already paid at the counter.
 */
export function settlementOf(loanPaisa: number, qrPaisa: number) {
  const serviceFeePaisa = Math.round((loanPaisa * SERVICE_FEE_BPS) / 10_000)
  const vatPaisa = Math.round((serviceFeePaisa * VAT_BPS) / 10_000)
  return {
    loanPaisa,
    qrPaisa,
    serviceFeePaisa,
    vatPaisa,
    settlementPaisa: loanPaisa + qrPaisa - serviceFeePaisa - vatPaisa,
  }
}
