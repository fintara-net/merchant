import type { IssueRewardFormValues } from './schemas'

/** One press of "Issue reward" and the details it was for */
export interface Attempt {
  key: string
  values: IssueRewardFormValues
}

const same = (a: IssueRewardFormValues, b: IssueRewardFormValues) =>
  a.productCode === b.productCode &&
  a.mobileNumber === b.mobileNumber &&
  a.customerReference === b.customerReference

/**
 * The idempotency key for this submit. Pressing again with the same details after a lost answer
 * (network error, timeout) reuses the key, so the server returns the first result rather than
 * issuing a second reward. Different details are a different reward and get a new key.
 * `previous` is cleared once the server has given a definite answer.
 */
export function attemptFor(
  previous: Attempt | null,
  values: IssueRewardFormValues,
  newKey: () => string = () => crypto.randomUUID(),
): Attempt {
  return previous && same(previous.values, values) ? previous : { key: newKey(), values }
}

const RUPEES = new Intl.NumberFormat('en-IN', {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
})

export const formatRupees = (amount: number) => `Rs ${RUPEES.format(amount)}`
