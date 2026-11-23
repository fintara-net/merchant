import { createFileRoute, Outlet, redirect } from '@tanstack/react-router'
import { sessionQueryOptions } from '@/features/auth/api'

/** Every Digital Lending page: Fintara staff only until lending has a permission of its own */
export const Route = createFileRoute('/_app/digital-lending')({
  beforeLoad: async ({ context }) => {
    const user = await context.queryClient.ensureQueryData(sessionQueryOptions)
    if (user.userType !== 'super-admin') throw redirect({ to: '/forbidden' })
  },
  component: Outlet,
})
