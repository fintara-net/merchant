import { createFileRoute, redirect } from '@tanstack/react-router'
import { firstAllowedPath } from '@/components/layout/nav-items'
import { Page } from '@/components/layout/page'
import { loadPermissions, PERMISSIONS, requirePermission } from '@/features/permissions'

export const Route = createFileRoute('/_app/')({
  beforeLoad: async ({ context }) => {
    // Roles decide which pages someone has: without Overview, open the first one they can use
    const granted = await loadPermissions(context.queryClient)
    const landing = firstAllowedPath(granted)
    if (!granted.includes(PERMISSIONS.DASHBOARD_VIEW) && landing) {
      throw redirect({ to: landing })
    }
    await requirePermission(context.queryClient, PERMISSIONS.DASHBOARD_VIEW)
  },
  component: OverviewPage,
})

function OverviewPage() {
  return <Page title="Overview" />
}
