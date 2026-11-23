import { createFileRoute, redirect } from '@tanstack/react-router'

/** Digital Lending has no page of its own yet: open Loans */
export const Route = createFileRoute('/_app/digital-lending/')({
  beforeLoad: () => {
    throw redirect({ to: '/digital-lending/loans', replace: true })
  },
})
