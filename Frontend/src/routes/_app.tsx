import { useQueryClient, useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute, redirect, useRouter } from '@tanstack/react-router'
import { AppShell } from '@/components/layout/app-shell'
import { logout, sessionQueryOptions } from '@/features/auth/api'
import { StepUpProvider } from '@/features/auth/step-up'
import { publicConfigQueryOptions } from '@/features/auth/two-factor'
import { ApiError, isUnauthorized } from '@/lib/api-client'

/** Pathless layout: every route under `_app/` requires a signed-in user. */
export const Route = createFileRoute('/_app')({
  beforeLoad: async ({ context: { queryClient }, location }) => {
    try {
      // One request gives the user and their permissions; the config says whether 2FA is on
      const [user] = await Promise.all([
        queryClient.ensureQueryData(sessionQueryOptions),
        queryClient.ensureQueryData(publicConfigQueryOptions),
      ])
      // A temporary password must be replaced first (the API refuses everything else too).
      // 2FA isn't forced here: changes ask for a code, or to set it up (StepUpProvider)
      if (user.mustChangePassword) throw redirect({ to: '/change-password' })
      return { user }
    } catch (error) {
      if (isUnauthorized(error)) {
        throw redirect({ to: '/login', search: { redirect: location.href } })
      }
      // Signed in, but this account may not use the dashboard: end the session
      if (error instanceof ApiError && error.status === 403) {
        await logout().catch(() => undefined)
        throw redirect({ to: '/login' })
      }
      throw error
    }
  },
  component: AppLayout,
})

function AppLayout() {
  const { data: user } = useSuspenseQuery(sessionQueryOptions)
  const { data: config } = useSuspenseQuery(publicConfigQueryOptions)
  const queryClient = useQueryClient()
  const router = useRouter()

  return (
    <StepUpProvider
      enabled={config.twoFactorEnabled}
      accountName={user.username}
      onSignedOut={() => {
        queryClient.clear()
        void router.navigate({ to: '/login' })
      }}
    >
      <AppShell />
    </StepUpProvider>
  )
}
