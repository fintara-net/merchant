import { createFileRoute, redirect } from '@tanstack/react-router'

/** The loans dashboard moved to Reports; old links and bookmarks land there */
export const Route = createFileRoute('/_app/digital-lending/loans/')({
  beforeLoad: () => {
    throw redirect({ to: '/digital-lending/reports', replace: true })
  },
})
