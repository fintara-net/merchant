import { createFileRoute, redirect } from '@tanstack/react-router'
import { z } from 'zod'

// Kept loose: Reports checks each value itself and drops what it doesn't accept
const searchSchema = z.object({
  q: z.string().optional().catch(undefined),
  status: z.string().optional().catch(undefined),
  page: z.number().optional().catch(undefined),
  pageSize: z.number().optional().catch(undefined),
})

/** The applications list moved to Reports; old links land there with their search and filters */
export const Route = createFileRoute('/_app/digital-lending/loans/applications/')({
  validateSearch: searchSchema,
  beforeLoad: ({ search }) => {
    throw redirect({ to: '/digital-lending/reports', search: search as never, replace: true })
  },
})
