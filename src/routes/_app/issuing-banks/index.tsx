import { useQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { Plus } from 'lucide-react'
import { PageHeader } from '@/components/layout/page-header'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { issuingBanksQueryOptions } from '@/features/issuing-banks/api'
import { Can, PERMISSIONS, requirePermission } from '@/features/permissions'
import { listSearchSchema } from '@/lib/schemas'

export const Route = createFileRoute('/_app/issuing-banks/')({
  validateSearch: listSearchSchema,
  beforeLoad: ({ context }) =>
    requirePermission(context.queryClient, PERMISSIONS.ISSUING_BANKS_READ),
  loaderDeps: ({ search }) => search,
  loader: ({ context, deps }) =>
    context.queryClient.ensureQueryData(issuingBanksQueryOptions(deps)),
  component: IssuingBanksPage,
})

function IssuingBanksPage() {
  const search = Route.useSearch()
  const { data } = useQuery(issuingBanksQueryOptions(search))

  return (
    <>
      <PageHeader
        title="Issuing banks"
        description="Banks issuing cards on the platform."
        actions={
          <Can permission={PERMISSIONS.ISSUING_BANKS_MANAGE}>
            <Button>
              <Plus className="size-4" /> Add bank
            </Button>
          </Can>
        }
      />
      <Card>
        <Table>
          <THead>
            <tr>
              <Th>Name</Th>
              <Th>Code</Th>
              <Th>Country</Th>
              <Th>Status</Th>
            </tr>
          </THead>
          <TBody>
            {data?.items.map((b) => (
              <tr key={b.id}>
                <Td className="font-medium">{b.name}</Td>
                <Td className="font-mono text-xs">{b.code}</Td>
                <Td>{b.country}</Td>
                <Td>
                  <Badge tone={b.active ? 'success' : 'neutral'}>
                    {b.active ? 'Active' : 'Inactive'}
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
