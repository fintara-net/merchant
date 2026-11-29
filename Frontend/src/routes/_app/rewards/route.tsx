import { createFileRoute, Outlet } from '@tanstack/react-router'
import { PERMISSIONS, requirePermission } from '@/features/permissions'

/** Every Rewards page needs the Rewards permission ("View"). The server checks it again. */
export const Route = createFileRoute('/_app/rewards')({
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.REWARDS_READ),
  component: Outlet,
})
