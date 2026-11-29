import { useQuery, useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute, Link, redirect } from '@tanstack/react-router'
import { CircleAlert, Gift } from 'lucide-react'
import { useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { EmptyState } from '@/components/ui/table'
import { sessionQueryOptions } from '@/features/auth/api'
import { PERMISSIONS, requirePermission } from '@/features/permissions'
import {
  IssuanceSummary,
  IssueRewardForm,
  rewardCatalogQueryOptions,
  rewardIssuanceQueryOptions,
  type RewardIssuance,
} from '@/features/rewards'

export const Route = createFileRoute('/_app/rewards/issue')({
  beforeLoad: async ({ context }) => {
    await requirePermission(context.queryClient, PERMISSIONS.REWARDS_CREATE)
    // Issuing signs with the bank's own engine credentials: only bank users have them.
    // The server refuses anyone else too.
    const user = await context.queryClient.ensureQueryData(sessionQueryOptions)
    if (user.userType !== 'bank') throw redirect({ to: '/forbidden' })
  },
  component: IssueRewardPage,
})

function IssueRewardPage() {
  const { data: user } = useSuspenseQuery(sessionQueryOptions)
  const catalog = useQuery(rewardCatalogQueryOptions)
  const [issued, setIssued] = useState<RewardIssuance | null>(null)

  return (
    <Page title="Issue reward" figures={[{ label: 'Bank', value: user.organisation?.name ?? '—' }]}>
      <div className="grid gap-8 lg:grid-cols-[minmax(0,28rem)_minmax(0,1fr)]">
        <section aria-labelledby="issue-heading">
          <h2 id="issue-heading" className="mb-4 text-base font-semibold">
            Reward and customer
          </h2>
          {catalog.isPending ? (
            <div className="flex flex-col gap-4">
              <Skeleton className="h-10" />
              <Skeleton className="h-10" />
              <Skeleton className="h-10 w-32 self-end" />
            </div>
          ) : catalog.isError ? (
            <EmptyState
              icon={<CircleAlert />}
              title="The rewards couldn't be loaded"
              description="Check your connection and try again."
              action={
                <Button variant="outline" onClick={() => void catalog.refetch()}>
                  Try again
                </Button>
              }
            />
          ) : !catalog.data.canIssue ? (
            <EmptyState
              icon={<Gift />}
              title="Rewards can't be issued right now"
              description={
                catalog.data.unavailable ??
                'No rewards are set up for your bank yet. Contact Fintara support.'
              }
            />
          ) : (
            <IssueRewardForm products={catalog.data.products} onIssued={setIssued} />
          )}
        </section>

        <section aria-labelledby="result-heading" aria-live="polite">
          <h2 id="result-heading" className="mb-4 text-base font-semibold">
            Result
          </h2>
          {issued ? (
            <LiveResult first={issued} />
          ) : (
            <p className="text-sm text-muted">
              The result shows here once the redemption engine has answered. Every reward, issued or
              not, is kept in{' '}
              <Link to="/rewards" className="font-medium text-primary hover:underline">
                Reward history
              </Link>
              .
            </p>
          )}
        </section>
      </div>
    </Page>
  )
}

/** The answer, refreshed while the engine is still processing it */
function LiveResult({ first }: { first: RewardIssuance }) {
  const { data } = useQuery({ ...rewardIssuanceQueryOptions(first.id), initialData: first })
  return <IssuanceSummary issuance={data} />
}
