import { createFileRoute } from '@tanstack/react-router'
import { Activity, ArrowLeftRight, Building2, Wallet } from 'lucide-react'
import { PageHeader } from '@/components/layout/page-header'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { PERMISSIONS, requirePermission } from '@/features/permissions'

export const Route = createFileRoute('/_app/')({
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.DASHBOARD_VIEW),
  component: Overview,
})

// Placeholder KPIs — replace with a real /dashboard/summary endpoint
const STATS = [
  { label: 'Volume (24h)', value: '$1.28M', icon: Wallet },
  { label: 'Transactions (24h)', value: '8,412', icon: ArrowLeftRight },
  { label: 'Success rate', value: '98.6%', icon: Activity },
  { label: 'Active issuing banks', value: '24', icon: Building2 },
]

function Overview() {
  const { user } = Route.useRouteContext()
  return (
    <>
      <PageHeader
        title={`Welcome back, ${user.name.split(' ')[0]}`}
        description="Today at a glance."
      />
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {STATS.map(({ label, value, icon: Icon }, i) =>
          i === 0 ? (
            // Lead KPI uses the brand gradient
            <Card
              key={label}
              className="relative overflow-hidden border-transparent bg-linear-to-br from-brand-600 to-brand-400 text-white shadow-lg shadow-brand-600/25"
            >
              <CardHeader className="flex-row items-center justify-between">
                <CardTitle className="text-white/75">{label}</CardTitle>
                <span className="grid size-9 place-items-center rounded-xl bg-white/15">
                  <Icon className="size-4" />
                </span>
              </CardHeader>
              <CardContent className="text-3xl font-bold tabular-nums">{value}</CardContent>
            </Card>
          ) : (
            <Card key={label}>
              <CardHeader className="flex-row items-center justify-between">
                <CardTitle>{label}</CardTitle>
                <span className="grid size-9 place-items-center rounded-xl bg-primary/10 text-primary">
                  <Icon className="size-4" />
                </span>
              </CardHeader>
              <CardContent className="text-3xl font-bold tabular-nums">{value}</CardContent>
            </Card>
          ),
        )}
      </div>
    </>
  )
}
