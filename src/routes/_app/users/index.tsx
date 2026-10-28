import { useQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { UserPlus } from 'lucide-react'
import { PageHeader } from '@/components/layout/page-header'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { Can, PERMISSIONS, requirePermission } from '@/features/permissions'
import { usersQueryOptions } from '@/features/users/api'
import { listSearchSchema } from '@/lib/schemas'

export const Route = createFileRoute('/_app/users/')({
  validateSearch: listSearchSchema,
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.USERS_READ),
  loaderDeps: ({ search }) => search,
  loader: ({ context, deps }) => context.queryClient.ensureQueryData(usersQueryOptions(deps)),
  component: UsersPage,
})

const STATUS_TONE = { active: 'success', invited: 'warning', disabled: 'neutral' } as const

function UsersPage() {
  const search = Route.useSearch()
  const { data } = useQuery(usersQueryOptions(search))

  return (
    <>
      <PageHeader
        title="User management"
        description="Manage who can access the dashboard and what they can do."
        actions={
          <Can permission={PERMISSIONS.USERS_MANAGE}>
            <Button>
              <UserPlus className="size-4" /> Invite user
            </Button>
          </Can>
        }
      />
      <Card>
        <Table>
          <THead>
            <tr>
              <Th>Name</Th>
              <Th>Email</Th>
              <Th>Role</Th>
              <Th>Status</Th>
            </tr>
          </THead>
          <TBody>
            {data?.items.map((u) => (
              <tr key={u.id}>
                <Td className="font-medium">{u.name}</Td>
                <Td className="text-muted">{u.email}</Td>
                <Td className="capitalize">{u.role}</Td>
                <Td>
                  <Badge tone={STATUS_TONE[u.status]} className="capitalize">
                    {u.status}
                  </Badge>
                </Td>
              </tr>
            ))}
          </TBody>
        </Table>
      </Card>
    </>
  )
}
