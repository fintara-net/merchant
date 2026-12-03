import { useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { Plus } from 'lucide-react'
import { useDeferredValue, useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { SearchInput } from '@/components/ui/search-input'
import { Segmented } from '@/components/ui/segmented'
import { toast } from '@/components/ui/toast'
import {
  MerchantsTable,
  merchantsQueryOptions,
  useSetMerchantActive,
  type Merchant,
} from '@/features/merchants'
import { sessionQueryOptions } from '@/features/auth/api'
import { PERMISSIONS, requirePermission, usePermissions } from '@/features/permissions'
import { formErrorsFrom } from '@/lib/form-errors'

export const Route = createFileRoute('/_app/merchants/')({
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.MERCHANTS_READ),
  loader: ({ context }) => context.queryClient.ensureQueryData(merchantsQueryOptions),
  component: MerchantsPage,
})

type StatusFilter = 'all' | 'active' | 'inactive' | 'onboarding'

const STATUS_OPTIONS = [
  { value: 'all', label: 'All' },
  { value: 'active', label: 'Active' },
  { value: 'inactive', label: 'Inactive' },
  { value: 'onboarding', label: 'In onboarding' },
] as const

const onboarded = (m: Merchant) => m.onboardingStatus === 'active'

/** Which status filter a merchant falls under: still being onboarded, or active/inactive */
const filterOf = (m: Merchant): Exclude<StatusFilter, 'all'> =>
  onboarded(m) ? m.status : 'onboarding'

function MerchantsPage() {
  const { data: merchants } = useSuspenseQuery(merchantsQueryOptions)
  const setMerchantActive = useSetMerchantActive()
  const navigate = useNavigate()
  const { can } = usePermissions()
  const canManage = can(PERMISSIONS.MERCHANTS_MANAGE)
  // Activating and deactivating stay with Fintara; merchants only onboard their own merchants
  const { data: user } = useSuspenseQuery(sessionQueryOptions)
  const isFintara = user.userType === 'super-admin'
  const [deactivating, setDeactivating] = useState<Merchant | null>(null)
  const [query, setQuery] = useState('')
  const [status, setStatus] = useState<StatusFilter>('all')
  const deferredQuery = useDeferredValue(query)

  const count = (filter: Exclude<StatusFilter, 'all'>) =>
    merchants.filter((m) => filterOf(m) === filter).length

  const needle = deferredQuery.trim().toLowerCase()
  const visible = merchants.filter(
    (m) =>
      (status === 'all' || filterOf(m) === status) &&
      (!needle ||
        [m.name, m.merchantCode, m.email, m.panNumber].some((v) =>
          v.toLowerCase().includes(needle),
        )),
  )
  const filtered = needle !== '' || status !== 'all'

  /** Opens a merchant's onboarding: where it was left, its review, or a step to edit */
  const openOnboarding = (merchant: Merchant, step?: 'company' | 'review') =>
    void navigate({ to: '/merchants/onboarding', search: { id: merchant.id, step } })

  const changeActive = async (merchant: Merchant, active: boolean) => {
    try {
      await setMerchantActive.mutateAsync({ id: merchant.id, active })
      toast.success(`${merchant.name} ${active ? 'activated' : 'deactivated'}`)
    } catch (error) {
      const failure = formErrorsFrom(error)
      toast.error(failure.root ?? "That change couldn't be saved. Try again.")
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
        { label: 'Active', value: count('active') },
        { label: 'Inactive', value: count('inactive') },
        { label: 'In onboarding', value: count('onboarding') },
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
        // Details are changed in onboarding, where they were entered
        onEdit={canManage ? (merchant) => openOnboarding(merchant, 'company') : undefined}
        onOpenOnboarding={
          canManage
            ? (merchant) =>
                openOnboarding(
                  merchant,
                  merchant.onboardingStatus === 'draft' ? undefined : 'review',
                )
            : undefined
        }
        onToggleActive={
          canManage && isFintara
            ? (merchant) =>
                merchant.status === 'active'
                  ? setDeactivating(merchant)
                  : void changeActive(merchant, true)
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

      <ConfirmDialog
        open={deactivating !== null}
        onClose={() => setDeactivating(null)}
        onConfirm={() => {
          if (deactivating) void changeActive(deactivating, false)
          setDeactivating(null)
        }}
        title="Deactivate merchant?"
        description={`${deactivating?.name ?? 'This merchant'} and its users won't be able to use the dashboard until it's activated again.`}
        confirmLabel="Deactivate"
        tone="danger"
      />
    </Page>
  )
}
