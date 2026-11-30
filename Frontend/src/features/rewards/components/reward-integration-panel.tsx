import { useQuery } from '@tanstack/react-query'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { toast } from '@/components/ui/toast'
import { formErrorsFrom } from '@/lib/form-errors'
import { rewardIntegrationQueryOptions, useSaveRewardIntegration } from '../api'
import { RewardIntegrationForm } from './reward-integration-form'

/** Super admin: a bank's reward set-up in a side panel. `bank` null closes it. */
export function RewardIntegrationPanel({
  bank,
  onClose,
}: {
  bank: { id: string; name: string } | null
  onClose: () => void
}) {
  return (
    <Dialog
      variant="sheet"
      open={bank !== null}
      onClose={onClose}
      title="Rewards set-up"
      description={bank?.name}
    >
      {bank && <PanelBody key={bank.id} bankId={bank.id} onClose={onClose} />}
    </Dialog>
  )
}

function PanelBody({ bankId, onClose }: { bankId: string; onClose: () => void }) {
  const integration = useQuery(rewardIntegrationQueryOptions(bankId))
  const save = useSaveRewardIntegration(bankId)

  if (integration.isPending) {
    return (
      <div className="flex flex-col gap-4">
        <Skeleton className="h-10" />
        <Skeleton className="h-10" />
        <Skeleton className="h-24" />
      </div>
    )
  }

  if (integration.isError) {
    return (
      <div className="flex flex-col items-start gap-3">
        <p className="text-sm text-danger">The set-up couldn&apos;t be loaded.</p>
        <Button variant="outline" onClick={() => void integration.refetch()}>
          Try again
        </Button>
      </div>
    )
  }

  return (
    <RewardIntegrationForm
      integration={integration.data}
      onCancel={onClose}
      onSubmit={async (values) => {
        try {
          await save.mutateAsync(values)
          toast.success(
            values.replaceSecret ? 'Rewards set-up and secret saved' : 'Rewards set-up saved',
          )
          onClose()
        } catch (error) {
          return formErrorsFrom(error)
        } finally {
          // Drop the mutation's copy of what was sent (it includes the secret)
          save.reset()
        }
      }}
    />
  )
}
