import { createFileRoute, redirect } from '@tanstack/react-router'

/** Old address: 2FA is set up from the two-factor page now (it's no longer forced at sign-in) */
export const Route = createFileRoute('/setup-2fa')({
  beforeLoad: () => {
    throw redirect({ to: '/two-factor' })
  },
})
