import { useQuery } from '@tanstack/react-query'
import { sessionQueryOptions } from '@/features/auth/api'
import { BankBadge } from './bank-badge'

/**
 * Under the code boxes: "I, {customer}, hereby authorize {merchant} for loan eligibility by
 * {bank}." with the bank's logo. The merchant is the one signed in; the super admin has none, so
 * `fallbackMerchant` is used. Wording is provisional (subject to change).
 */
export function AuthorizationNote({
  customerName,
  fallbackMerchant,
  bank,
}: {
  customerName: string
  fallbackMerchant: string
  bank: { code: string; name: string }
}) {
  const { data: user } = useQuery(sessionQueryOptions)
  const merchantName = user?.organisation?.name ?? fallbackMerchant
  return (
    <p className="mt-2 w-full border-t border-rule pt-4 text-lg leading-10 text-muted">
      I, <span className="font-semibold text-foreground">{customerName}</span>, hereby authorize{' '}
      <span className="font-semibold text-foreground">{merchantName}</span> for loan eligibility by{' '}
      <span className="inline-flex items-center gap-1.5 align-middle">
        <BankBadge bank={bank} className="h-10 w-24 rounded-md border border-border px-1.5 py-1" />
        <span className="font-semibold text-foreground">{bank.name}</span>
      </span>
      .
    </p>
  )
}
