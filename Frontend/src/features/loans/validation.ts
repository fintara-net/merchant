import { rs } from './format'
import type { Bank } from './types'

/** The customer's bank details on a new application */
export interface CustomerFields {
  bankId: string
  accountNumber: string
  accountName: string
  mobile: string
}

export type CustomerErrors = Partial<Record<keyof CustomerFields, string>>

/** The same checks the LOS API makes, so staff see problems as they type */
export function validateCustomer(f: CustomerFields): CustomerErrors {
  const errors: CustomerErrors = {}
  if (!f.bankId) errors.bankId = 'Choose a bank.'
  if (!/^\d{8,20}$/.test(f.accountNumber)) {
    errors.accountNumber = f.accountNumber
      ? 'Use 8 to 20 digits, numbers only.'
      : 'Enter the account number.'
  }
  if (f.accountName.trim().replace(/[^A-Za-z]/g, '').length < 3) {
    errors.accountName = 'Enter the name exactly as on the bank account.'
  }
  if (!/^9[78]\d{8}$/.test(f.mobile)) {
    errors.mobile = f.mobile
      ? 'Enter a 10-digit number starting with 98 or 97.'
      : 'Enter the mobile number.'
  }
  return errors
}

export const FIELD_NAMES: Record<keyof CustomerFields, string> = {
  bankId: 'bank',
  accountNumber: 'account number',
  accountName: 'account name',
  mobile: 'mobile number',
}

/** Why a bank's lending rules rule out this plan, or null when they don't */
export function bankMismatch(
  bank: Pick<Bank, 'name' | 'tenures' | 'minLoanPaisa' | 'maxLoanPaisa'>,
  plan: { tenure: number; loanPaisa: number },
): string | null {
  if (bank.tenures?.length && !bank.tenures.includes(plan.tenure)) {
    return `${bank.name} lends over ${bank.tenures.join(', ')} installments only.`
  }
  if (bank.minLoanPaisa != null && plan.loanPaisa < bank.minLoanPaisa) {
    return `${bank.name} lends from ${rs(bank.minLoanPaisa)}.`
  }
  if (bank.maxLoanPaisa != null && plan.loanPaisa > bank.maxLoanPaisa) {
    return `${bank.name} lends up to ${rs(bank.maxLoanPaisa)}.`
  }
  return null
}
