import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link } from '@tanstack/react-router'
import { CircleAlert, CircleCheck } from 'lucide-react'
import { Page } from '@/components/layout/page'
import { buttonVariants } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { EmptyState } from '@/components/ui/table'
import {
  applicationQueryOptions,
  applicationHeading,
  ApplicationSteps,
  stageRef,
  useLoanAction,
} from '@/features/loans'
import { PERMISSIONS, requirePermission } from '@/features/permissions'

export const Route = createFileRoute('/_app/digital-lending/loans/applications/$applicationId')({
  // Running an application needs "Add" on Digital Lending
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.LENDING_CREATE),
  component: ApplicationPage,
})

/** One application, from the customer's code to the receipt. The screen follows its stage. */
function ApplicationPage() {
  const { applicationId } = Route.useParams()
  const { data: app, error, isPending, refetch } = useQuery(applicationQueryOptions(applicationId))
  const run = useLoanAction()

  if (isPending) {
    return (
      <Page title="Loan application" panel={false}>
        <Skeleton className="h-80 w-full" />
      </Page>
    )
  }

  if (!app) {
    return (
      <Page title="Loan application">
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't open this application"
          description={
            error instanceof Error ? error.message : 'Check your connection, then try again.'
          }
          action={
            <Link to="/digital-lending/reports" className={buttonVariants({ variant: 'outline' })}>
              Back to applications
            </Link>
          }
        />
      </Page>
    )
  }

  const heading = applicationHeading(app)
  // The number for the stage reached, as in the demo (Application No. … DOI No.)
  const ref = stageRef({
    stage: app.stage,
    reference: app.reference,
    eligibilityNo: app.eligibilityNo,
    preApprovalNo: app.offer?.preApprovalNo,
    deliveryInvoiceNo: app.booking?.deliveryInvoiceNo,
  })
  return (
    <Page
      title={heading.title}
      description={heading.description}
      tone={heading.tone}
      icon={heading.tone === 'success' ? <CircleCheck aria-hidden /> : undefined}
      bandAside={
        // The stage's number, e.g. the Pre-Approval No., on the band's right
        <div
          className={cn(
            'rounded-xl px-4 py-2 ring-1',
            heading.tone === 'success'
              ? 'bg-surface ring-success/30'
              : 'bg-white/15 ring-white/30 backdrop-blur-sm',
          )}
        >
          <span className="block text-left leading-tight">
            <span
              className={cn(
                'block text-xs font-medium',
                heading.tone === 'success' ? 'text-muted' : 'text-white',
              )}
            >
              {ref.label}
            </span>
            <span
              className={cn(
                'block text-xl font-bold tracking-wider tabular-nums',
                heading.tone === 'success' ? 'text-success' : 'text-white',
              )}
            >
              {ref.value}
            </span>
          </span>
        </div>
      }
      panel={false}
    >
      {error && (
        <p role="alert" className="rounded-md bg-warning-soft px-4 py-2 text-sm text-warning">
          Couldn&apos;t refresh: {error.message}
        </p>
      )}
      <ApplicationSteps app={app} run={run} reload={refetch} />
    </Page>
  )
}
