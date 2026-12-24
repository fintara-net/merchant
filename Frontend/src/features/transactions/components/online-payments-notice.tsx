import { CircleAlert } from 'lucide-react'

/** Says that the list and its total are missing the online payments */
export function OnlinePaymentsNotice() {
  return (
    <p
      role="status"
      className="flex items-start gap-2 border-b border-rule bg-warning-soft px-4 py-2 text-sm text-warning"
    >
      <CircleAlert className="mt-0.5 size-4 shrink-0" aria-hidden />
      <span>
        <span className="font-semibold">Online payments are unavailable right now.</span> Card and
        QR transactions still show. Online payments come back here by themselves once the payment
        gateway can be read again.
      </span>
    </p>
  )
}
