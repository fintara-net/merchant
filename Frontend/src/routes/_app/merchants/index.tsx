import { useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { Plus } from 'lucide-react'
import { useDeferredValue, useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { SearchInput } from '@/components/ui/search-input'
import { Segmented } from '@/components/ui/segmented'
import { toast } from '@/components/ui/toast'
import {
  MerchantForm,
  MerchantsTable,
  merchantsQueryOptions,
  useUpdateMerchant,
  type Merchant,
  type MerchantFormValues,
} from '@/features/merchants'
import { PERMISSIONS, requirePermission, usePermissions } from '@/features/permissions'
import { formErrorsFrom } from '@/lib/form-errors'

export const Route = createFileRoute('/_app/merchants/')({
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.MERCHANTS_READ),
  loader: ({ context }) => context.queryClient.ensureQueryData(merchantsQueryOptions),
  component: MerchantsPage,
})

type DialogState = { mode: 'edit'; merchant: Merchant } | null
type StatusFilter = 'all' | 'active' | 'inactive'

const STATUS_OPTIONS = [
  { value: 'all', label: 'All' },
  { value: 'active', label: 'Active' },
  { value: 'inactive', label: 'Inactive' },
] as const

function MerchantsPage() {
  const { data: merchants } = useSuspenseQuery(merchantsQueryOptions)
  const updateMerchant = useUpdateMerchant()
  const navigate = useNavigate()
  const { can } = usePermissions()
  const canManage = can(PERMISSIONS.MERCHANTS_MANAGE)
  const [dialog, setDialog] = useState<DialogState>(null)
  const [query, setQuery] = useState('')
  const [status, setStatus] = useState<StatusFilter>('all')
  const deferredQuery = useDeferredValue(query)
  const close = () => setDialog(null)

  const editing = dialog?.merchant ?? null
  const activeCount = merchants.filter((m) => m.status === 'active').length

  const needle = deferredQuery.trim().toLowerCase()
  const visible = merchants.filter(
    (m) =>
      (status === 'all' || m.status === status) &&
      (!needle ||
        [m.name, m.merchantCode, m.email, m.panNumber].some((v) =>
          v.toLowerCase().includes(needle),
        )),
  )
  const filtered = needle !== '' || status !== 'all'

  // Duplicate codes and PAN numbers are checked by the server and shown per field
  const save = async (values: MerchantFormValues) => {
    if (!editing) return
    try {
      await updateMerchant.mutateAsync({ id: editing.id, values })
      toast.success(`${values.name} updated`)
      close()
    } catch (error) {
      return formErrorsFrom(error)
    }
  }

  const addButton = canManage && (
    // New merchants are onboarded step by step on their own page
    <Button onClick={() => void navigate({ to: '/merchants/onboarding' })}>
      <Plus /> Merchant onboarding
    </Button>
  )

  return (
    <Page
      title="Merchants"
      figures={[
        { label: 'Merchants', value: merchants.length },
        { label: 'Active', value: activeCount },
        { label: 'Inactive', value: merchants.length - activeCount },
      ]}
      toolbar={
        merchants.length > 0 && (
          <>
            <SearchInput
              label="Search merchants"
              placeholder="Search name, code, email or PAN"
              value={query}
              onChange={setQuery}
              className="sm:w-72"
            />
            <Segmented
              label="Status"
              options={STATUS_OPTIONS}
              value={status}
              onChange={setStatus}
            />
          </>
        )
      }
      actions={addButton}
      flush
    >
      <MerchantsTable
        merchants={visible}
        canManageUsers={can(PERMISSIONS.USERS_MANAGE)}
        onEdit={canManage ? (merchant) => setDialog({ mode: 'edit', merchant }) : undefined}
        onOpenOnboarding={
          canManage
            ? (merchant) =>
                void navigate({
                  to: '/merchants/onboarding',
                  // A draft picks up at the start; anything further along opens on the review
                  search: {
                    id: merchant.id,
                    step: merchant.onboardingStatus === 'draft' ? undefined : 'review',
                  },
                })
            : undefined
        }
        emptyAction={addButton}
        onClearFilters={
          filtered
            ? () => {
                setQuery('')
                setStatus('all')
              }
            : undefined
        }
      />

      <Dialog
        variant="sheet"
        open={dialog !== null}
        onClose={close}
        title="Edit merchant"
        description={editing?.name}
        className="max-w-xl"
      >
        <MerchantForm
          key={editing?.id ?? 'new'}
          defaultValues={editing ?? undefined}
          submitLabel="Save changes"
          onSubmit={save}
          onCancel={close}
        />
      </Dialog>
    </Page>
  )
}
