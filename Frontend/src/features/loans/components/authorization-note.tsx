import { useQuery } from '@tanstack/react-query'
import { sessionQueryOptions } from '@/features/auth/api'

/**
 * Under the code boxes: "I, {customer}, hereby authorize {merchant} for loan eligibility."
 * The merchant is the one signed in; the super admin has none, so `fallbackMerchant` is used.
 * Wording is provisional (subject to change).
 */
export function AuthorizationNote({
  customerName,
  fallbackMerchant,
}: {
  customerName: string
  fallbackMerchant: string
}) {
  const { data: user } = useQuery(sessionQueryOptions)
  const merchantName = user?.organisation?.name ?? fallbackMerchant
  return (
    <p className="mt-2 w-full border-t border-rule pt-3 text-xs text-muted">
      I, <span className="font-semibold text-foreground">{customerName}</span>, hereby authorize{' '}
      <span className="font-semibold text-foreground">{merchantName}</span> for loan eligibility.
    </p>
  )
}
