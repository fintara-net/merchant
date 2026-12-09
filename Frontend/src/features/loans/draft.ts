import type { NewApplication } from './types'

/** How the new-application page should start */
export type ApplyEntry =
  /** "Edit details" on the code screen: bring back what was sent */
  | { kind: 'restore'; draft: NewApplication }
  /** After a rejection: same product, plan and name, another bank */
  | {
      kind: 'retry'
      productId: string
      tenure: number
      accountName: string
      excludeBankId: string
      /** Sold at the same outlet */
      outletId?: string
    }

/**
 * Kept in memory only, never in browser storage, because it holds the customer's account number
 * and mobile. Reloading the page clears it, as in LOS.
 */
let lastSent: NewApplication | null = null
let entry: ApplyEntry | null = null

export const applicationDraft = {
  /** Remember the form just sent, for "Edit details" */
  save(value: NewApplication) {
    lastSent = { ...value }
  },
  /** Open the new-application page with the last form sent */
  restore() {
    entry = lastSent ? { kind: 'restore', draft: lastSent } : null
    lastSent = null
  },
  /** Open the new-application page to try another bank */
  retry(value: Extract<ApplyEntry, { kind: 'retry' }>) {
    entry = value
  },
  /** What the new-application page should start with (read, then `consumed`) */
  peek(): ApplyEntry | null {
    return entry
  },
  /** The new-application page has used the entry, so a later visit starts empty */
  consumed() {
    entry = null
  },
  clear() {
    lastSent = null
    entry = null
  },
}
