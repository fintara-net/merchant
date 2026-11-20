import { useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { BranchDetail, onboardingQueryOptions } from '@/features/merchants'
import { PERMISSIONS, requirePermission } from '@/features/permissions'

export const Route = createFileRoute('/_app/merchants/$merchantId/branches/$branchId')({
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.MERCHANTS_READ),
  loader: ({ context, params }) =>
    context.queryClient.ensureQueryData(onboardingQueryOptions(params.merchantId)),
  component: BranchPage,
})

function BranchPage() {
  const { merchantId, branchId } = Route.useParams()
  const navigate = Route.useNavigate()
  const { data: merchant } = useSuspenseQuery(onboardingQueryOptions(merchantId))
  return (
    <BranchDetail
      merchant={merchant}
      branchId={branchId}
      onBack={() => void navigate({ to: '/merchants' })}
    />
  )
}
