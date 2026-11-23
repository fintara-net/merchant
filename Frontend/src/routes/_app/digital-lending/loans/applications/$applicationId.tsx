import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link } from '@tanstack/react-router'
import { CircleAlert, Hash } from 'lucide-react'
import { Page } from '@/components/layout/page'
import { buttonVariants } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { EmptyState } from '@/components/ui/table'
import {
  applicationQueryOptions,
  ApplicationSteps,
  STAGE_HEADINGS,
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
            <Link
              to="/digital-lending/loans/applications"
              className={buttonVariants({ variant: 'outline' })}
            >
              Back to applications
            </Link>
          }
        />
      </Page>
    )
  }

  const heading = STAGE_HEADINGS[app.stage]
  return (
    <Page
      title={heading.title}
      bandAside={
        <div className="flex items-center gap-3 rounded-xl bg-white/15 py-2 pr-4 pl-2 ring-1 ring-white/30 backdrop-blur-sm">
          <span
            aria-hidden
            className="grid size-9 place-items-center rounded-lg bg-white text-primary [&_svg]:size-4.5"
          >
            <Hash />
          </span>
          <span className="text-left leading-tight">
            <span className="block text-xs font-medium text-white">Loan eligibility no.</span>
            <span className="block text-xl font-bold tracking-wider text-white tabular-nums">
              {app.reference}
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
