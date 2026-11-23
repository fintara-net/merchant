import { createFileRoute, Outlet } from '@tanstack/react-router'
import { PERMISSIONS, requirePermission } from '@/features/permissions'

/** Every Digital Lending page needs the Digital Lending permission ("View") */
export const Route = createFileRoute('/_app/digital-lending')({
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.LENDING_READ),
  component: Outlet,
})
