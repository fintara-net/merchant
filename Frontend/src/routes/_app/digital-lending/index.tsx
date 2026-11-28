import { createFileRoute, redirect } from '@tanstack/react-router'

/** Digital Lending has no page of its own: open Reports, so nothing new is started by accident */
export const Route = createFileRoute('/_app/digital-lending/')({
  beforeLoad: () => {
    throw redirect({ to: '/digital-lending/reports', replace: true })
  },
})
