import { createFileRoute, redirect } from '@tanstack/react-router'
import { firstAllowedPath } from '@/components/layout/nav-items'
import { loadPermissions } from '@/features/permissions'

/**
 * `/` only picks where someone lands: the first page their role allows (sign-in, 2FA setup and
 * links to `/` all come here). The Super Admin Overview that used to live here is switched off
 * for now; its code is kept, commented out, below.
 */
export const Route = createFileRoute('/_app/')({
  beforeLoad: async ({ context }) => {
    const landing = firstAllowedPath(await loadPermissions(context.queryClient))
    throw redirect({ to: landing ?? '/forbidden' })
  },
})

// ---- Overview (switched off; restore by uncommenting and adding it back to NAV_ENTRIES) ----
//
// import { useQuery, useSuspenseQuery } from '@tanstack/react-query'
// import { createFileRoute, Link, redirect } from '@tanstack/react-router'
// import { BarChart3, CircleAlert } from 'lucide-react'
// import type { ReactNode } from 'react'
// import { firstAllowedPath } from '@/components/layout/nav-items'
// import { Page } from '@/components/layout/page'
// import { Button } from '@/components/ui/button'
// import { Segmented } from '@/components/ui/segmented'
// import { Select } from '@/components/ui/select'
// import { Skeleton } from '@/components/ui/skeleton'
// import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
// import { sessionQueryOptions } from '@/features/auth/api'
// import { useOrganisationOptions } from '@/features/organisations'
// import {
//   overviewQueryOptions,
//   overviewSearchSchema,
//   SalesChart,
//   type Overview,
//   type OverviewSearch,
// } from '@/features/overview'
// import { loadPermissions, PERMISSIONS, requirePermission } from '@/features/permissions'
// import {
//   DATE_RANGE_LABELS,
//   DATE_RANGES,
//   DEFAULT_DATE_RANGE,
//   formatMoney,
//   PAYMENT_MODE_LABELS,
//   PAYMENT_MODES,
//   TRANSACTION_STATUSES,
//   TransactionStatusBadge,
//   type DateRange,
// } from '@/features/transactions'
// import { parseOption } from '@/lib/parse-option'
//
// export const Route = createFileRoute('/_app/')({
//   validateSearch: overviewSearchSchema,
//   beforeLoad: async ({ context }) => {
//     // Roles decide which pages someone has: without Overview, open the first one they can use
//     const granted = await loadPermissions(context.queryClient)
//     const landing = firstAllowedPath(granted)
//     if (!granted.includes(PERMISSIONS.DASHBOARD_VIEW) && landing) {
//       throw redirect({ to: landing })
//     }
//     await requirePermission(context.queryClient, PERMISSIONS.DASHBOARD_VIEW)
//   },
//   component: OverviewPage,
// })
//
// const RANGE_OPTIONS = DATE_RANGES.map((r) => ({ value: r, label: DATE_RANGE_LABELS[r] }))
// const COUNT = new Intl.NumberFormat('en-IN')
//
// /** How a payment's period reads in a sentence */
// const PERIOD: Record<DateRange, string> = {
//   today: 'today',
//   yesterday: 'yesterday',
//   '7d': 'in the last 7 days',
//   '30d': 'in the last 30 days',
//   month: 'this month',
// }
//
// function OverviewPage() {
//   const search = Route.useSearch()
//   const navigate = Route.useNavigate()
//   const { data: user } = useSuspenseQuery(sessionQueryOptions)
//   const { merchants } = useOrganisationOptions()
//   const { data, isPending, isError, refetch } = useQuery(overviewQueryOptions(search))
//   const range = search.range ?? DEFAULT_DATE_RANGE
//
//   const update = (patch: Partial<OverviewSearch>) =>
//     void navigate({ search: (prev) => ({ ...prev, ...patch }), replace: true })
//
//   const notMoney = data
//     ? data.statuses.voided.count + data.statuses.reversed.count + data.statuses.refunded.count
//     : 0
//
//   return (
//     <Page
//       title="Overview"
//       figures={
//         data
//           ? [
//               {
//                 label: 'Successful sales (NPR)',
//                 value: formatMoney(data.successful.amount),
//                 note: `${COUNT.format(data.successful.count)} sales ${PERIOD[range]}`,
//               },
//               { label: 'Failed', value: COUNT.format(data.statuses.failed.count) },
//               { label: 'Pending', value: COUNT.format(data.statuses.pending.count) },
//               {
//                 label: 'Voided, reversed or refunded',
//                 value: COUNT.format(notMoney),
//               },
//             ]
//           : undefined
//       }
//       bandAside={
//         <>
//           <div className="w-full sm:hidden">
//             <Select
//               aria-label="Period"
//               value={range}
//               onChange={(e) =>
//                 update({ range: parseOption(overviewSearchSchema.shape.range, e.target.value) })
//               }
//             >
//               {RANGE_OPTIONS.map((o) => (
//                 <option key={o.value} value={o.value}>
//                   {o.label}
//                 </option>
//               ))}
//             </Select>
//           </div>
//           <Segmented
//             label="Period"
//             options={RANGE_OPTIONS}
//             value={range}
//             onChange={(r) => update({ range: r })}
//             className="hidden sm:inline-flex"
//           />
//         </>
//       }
//       toolbar={
//         // Merchant users always see their own merchant; this filter is for Fintara staff
//         user.userType === 'super-admin' && (
//           <Select
//             aria-label="Merchant"
//             value={search.merchant ?? ''}
//             onChange={(e) => update({ merchant: e.target.value || undefined })}
//             className="sm:w-60"
//           >
//             <option value="">All merchants</option>
//             {merchants.map((m) => (
//               <option key={m.id} value={m.id}>
//                 {m.name}
//               </option>
//             ))}
//           </Select>
//         )
//       }
//     >
//       {isError ? (
//         <EmptyState
//           icon={<CircleAlert />}
//           title="Couldn't load the overview"
//           description="Check your connection, then try again."
//           action={
//             <Button variant="outline" onClick={() => void refetch()}>
//               Try again
//             </Button>
//           }
//         />
//       ) : isPending || !data ? (
//         <div className="flex flex-col gap-4">
//           <Skeleton className="h-64 w-full" />
//           <Skeleton className="h-32 w-full" />
//         </div>
//       ) : (
//         <OverviewBody data={data} range={range} merchant={search.merchant} />
//       )}
//     </Page>
//   )
// }
//
// function OverviewBody({
//   data,
//   range,
//   merchant,
// }: {
//   data: Overview
//   range: DateRange
//   merchant: string | undefined
// }) {
//   const totalSales = TRANSACTION_STATUSES.reduce((sum, s) => sum + data.statuses[s].count, 0)
//
//   if (totalSales === 0) {
//     return (
//       <EmptyState
//         icon={<BarChart3 />}
//         title={`No sales ${PERIOD[range]}`}
//         description="Card and QR payments appear here as they're processed. Try a longer period."
//       />
//     )
//   }
//
//   return (
//     <div className="flex flex-col gap-6">
//       <Panel
//         title={`Successful sales by ${data.bucket === 'hour' ? 'hour' : 'day'} (NPR)`}
//         aside={
//           <Link
//             to="/transactions"
//             search={{ range, merchant, status: 'success' }}
//             className="text-sm font-medium text-primary underline-offset-4 hover:underline"
//           >
//             View transactions
//           </Link>
//         }
//       >
//         <SalesChart series={data.series} bucket={data.bucket} />
//       </Panel>
//
//       <div className="grid gap-6 lg:grid-cols-2">
//         <Panel title="Card and QR">
//           <div className="flex flex-col gap-4">
//             {PAYMENT_MODES.map((mode) => {
//               const m = data.modes[mode]
//               const share = data.successful.amount > 0 ? m.amount / data.successful.amount : 0
//               return (
//                 <div key={mode} className="flex flex-col gap-1.5">
//                   <div className="flex items-baseline justify-between gap-3 text-sm">
//                     <span className="font-medium">{PAYMENT_MODE_LABELS[mode]}</span>
//                     <span className="tabular-nums">
//                       NPR {formatMoney(m.amount)}{' '}
//                       <span className="text-muted">
//                         ({Math.round(share * 100)}%, {COUNT.format(m.count)} sales)
//                       </span>
//                     </span>
//                   </div>
//                   {/* Share of successful sales: the brand violet on a grey track */}
//                   <div className="h-2 rounded-full bg-accent" aria-hidden>
//                     <div
//                       className="h-2 rounded-full bg-brand-gradient"
//                       style={{ width: `${share * 100}%` }}
//                     />
//                   </div>
//                 </div>
//               )
//             })}
//           </div>
//         </Panel>
//
//         <Panel title="Sales by final status">
//           <Table>
//             <THead>
//               <tr>
//                 <Th>Status</Th>
//                 <Th className="text-right">Sales</Th>
//                 <Th className="text-right">Amount (NPR)</Th>
//               </tr>
//             </THead>
//             <TBody>
//               {TRANSACTION_STATUSES.map((s) => (
//                 <tr key={s}>
//                   <Td>
//                     <TransactionStatusBadge status={s} />
//                   </Td>
//                   <Td className="text-right tabular-nums">
//                     {COUNT.format(data.statuses[s].count)}
//                   </Td>
//                   <Td className="text-right tabular-nums">
//                     {formatMoney(data.statuses[s].amount)}
//                   </Td>
//                 </tr>
//               ))}
//             </TBody>
//           </Table>
//         </Panel>
//       </div>
//
//       <Panel title="Top outlets by successful sales">
//         {data.topOutlets.length === 0 ? (
//           <p className="text-sm text-muted">No successful sales came from a terminal yet.</p>
//         ) : (
//           <Table>
//             <THead>
//               <tr>
//                 <Th>Store</Th>
//                 <Th>Outlet</Th>
//                 <Th>TID</Th>
//                 <Th className="text-right">Sales</Th>
//                 <Th className="text-right">Amount (NPR)</Th>
//               </tr>
//             </THead>
//             <TBody>
//               {data.topOutlets.map((o) => (
//                 <tr key={`${o.terminalId}-${o.storeName}`}>
//                   <Td className="max-w-56 truncate font-medium">{o.storeName}</Td>
//                   <Td>
//                     {o.outletName ? (
//                       <>
//                         {o.outletName}
//                         <span className="block text-xs text-muted">{o.branchName}</span>
//                       </>
//                     ) : (
//                       <span className="text-muted">Not linked to an outlet</span>
//                     )}
//                   </Td>
//                   <Td>{o.terminalId}</Td>
//                   <Td className="text-right tabular-nums">{COUNT.format(o.count)}</Td>
//                   <Td className="text-right font-semibold tabular-nums">{formatMoney(o.amount)}</Td>
//                 </tr>
//               ))}
//             </TBody>
//           </Table>
//         )}
//       </Panel>
//     </div>
//   )
// }
//
// function Panel({
//   title,
//   aside,
//   children,
// }: {
//   title: string
//   aside?: ReactNode
//   children: ReactNode
// }) {
//   return (
//     <section className="rounded-md border border-border p-4">
//       <div className="mb-3 flex items-center justify-between gap-3">
//         <h2 className="text-sm font-semibold">{title}</h2>
//         {aside}
//       </div>
//       {children}
//     </section>
//   )
// }
