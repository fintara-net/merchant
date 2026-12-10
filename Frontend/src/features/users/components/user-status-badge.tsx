import { Badge } from '@/components/ui/badge'
import type { ManagedUser } from '../schemas'

/** Only shown while emailing the sign-in details is under way or has failed */
export function CredentialDeliveryBadge({
  user,
}: {
  user: Pick<ManagedUser, 'credentialDelivery'>
}) {
  if (user.credentialDelivery === 'pending')
    return <Badge tone="neutral">Sending credentials…</Badge>
  if (user.credentialDelivery === 'not-delivered')
    return <Badge tone="danger">Credentials not delivered</Badge>
  return null
}

export function UserStatusBadge({ user }: { user: Pick<ManagedUser, 'status' | 'locked'> }) {
  if (user.locked) return <Badge tone="warning">Locked</Badge>
  return user.status === 'active' ? (
    <Badge tone="success">Active</Badge>
  ) : (
    <Badge tone="neutral">Inactive</Badge>
  )
}
