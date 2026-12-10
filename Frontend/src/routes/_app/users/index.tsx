import { useQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { CircleAlert, Plus, X } from 'lucide-react'
import { useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { Dialog } from '@/components/ui/dialog'
import { TemporaryPasswordDialog } from '@/components/ui/temporary-password-dialog'
import { Pagination } from '@/components/ui/pagination'
import { Select } from '@/components/ui/select'
import { EmptyState } from '@/components/ui/table'
import { toast } from '@/components/ui/toast'
import { sessionQueryOptions } from '@/features/auth/api'
import { useOrganisationOptions } from '@/features/organisations'
import { PERMISSIONS, requirePermission, usePermissions } from '@/features/permissions'
import { PlaceFilter } from '@/features/organisations'
import {
  MerchantUserGroups,
  merchantGroupsQueryOptions,
  userListLayout,
  UserForm,
  UsersTable,
  type UserActions,
  USER_TYPE_LABELS,
  USER_TYPES,
  usersQueryOptions,
  usersSearchSchema,
  useChangeUserRole,
  useCreateUser,
  useResendCredentials,
  useResetPassword,
  useResetTwoFactor,
  useUpdateUser,
  useUserCommand,
  type ManagedUser,
  type UserFormValues,
} from '@/features/users'
import { formErrorsFrom } from '@/lib/form-errors'
import { parseOption } from '@/lib/parse-option'

export const Route = createFileRoute('/_app/users/')({
  validateSearch: usersSearchSchema,
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.USERS_READ),
  component: UsersPage,
})

type ConfirmAction =
  | 'lock'
  | 'unlock'
  | 'deactivate'
  | 'activate'
  | 'reset-password'
  | 'resend-credentials'
  | 'reset-2fa'

type DialogState =
  | { mode: 'add' }
  | { mode: 'edit'; user: ManagedUser }
  | { mode: 'confirm'; action: ConfirmAction; user: ManagedUser }
  | null

const CONFIRM_TEXT: Record<
  ConfirmAction,
  { title: string; description: (u: string) => string; label: string; tone: 'primary' | 'danger' }
> = {
  lock: {
    title: 'Lock user?',
    description: (u) => `${u} won't be able to sign in until the account is unlocked.`,
    label: 'Lock',
    tone: 'danger',
  },
  unlock: {
    title: 'Unlock user?',
    description: (u) => `${u} will be able to sign in again.`,
    label: 'Unlock',
    tone: 'primary',
  },
  deactivate: {
    title: 'Deactivate user?',
    description: (u) => `${u} will be marked inactive and won't be able to sign in.`,
    label: 'Deactivate',
    tone: 'danger',
  },
  activate: {
    title: 'Activate user?',
    description: (u) => `${u} will be marked active and able to sign in.`,
    label: 'Activate',
    tone: 'primary',
  },
  'reset-password': {
    title: 'Reset password?',
    description: (u) =>
      `${u} will be signed out and their current password will stop working. You'll get a new temporary password to give them.`,
    label: 'Reset password',
    tone: 'danger',
  },
  'resend-credentials': {
    title: 'Resend credentials?',
    description: (u) =>
      `${u} will be emailed a new temporary password. Any password sent before stops working.`,
    label: 'Resend',
    tone: 'primary',
  },
  'reset-2fa': {
    title: 'Reset two-factor sign-in?',
    description: (u) =>
      `Do this if ${u} lost their phone. They'll be signed out, their authenticator app and recovery codes will stop working, and they can set up a new authenticator afterwards.`,
    label: 'Reset two-factor',
    tone: 'danger',
  },
}

/** Confirmation shown after each action */
const DONE_TEXT: Record<ConfirmAction, (u: string) => string | null> = {
  lock: (u) => `${u} locked`,
  unlock: (u) => `${u} unlocked`,
  deactivate: (u) => `${u} deactivated`,
  activate: (u) => `${u} activated`,
  // The temporary-password box is the confirmation
  'reset-password': () => null,
  'resend-credentials': (u) => `Sending new credentials to ${u}`,
  'reset-2fa': (u) => `Two-factor sign-in reset for ${u}`,
}

const DEFAULT_PAGE_SIZE = 10

function UsersPage() {
  const { merchants } = useOrganisationOptions()
  const { can } = usePermissions()
  // Each action follows its own permission; the server also keeps merchant users inside
  // their own merchant
  const canCreate = can(PERMISSIONS.USERS_CREATE)
  const canUpdate = can(PERMISSIONS.USERS_UPDATE)
  const canDeactivate = can(PERMISSIONS.USERS_DEACTIVATE)
  const canLock = can(PERMISSIONS.USERS_LOCK)
  const canResetPassword = can(PERMISSIONS.USERS_RESET_PASSWORD)
  const canResetTwoFactor = can(PERMISSIONS.USERS_RESET_TWO_FACTOR)
  const hasRowActions =
    canUpdate || canDeactivate || canLock || canResetPassword || canResetTwoFactor
  const { data: me } = useQuery(sessionQueryOptions)
  const ownMerchant = me?.userType === 'merchant' ? (me.organisation ?? undefined) : undefined
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const [dialog, setDialog] = useState<DialogState>(null)
  const [selected, setSelected] = useState<Set<string>>(new Set())
  const [newLogin, setNewLogin] = useState<{
    username: string
    password: string
    /** true after a password reset, false for a newly created login */
    reset: boolean
  } | null>(null)
  const close = () => setDialog(null)

  const pageSize = search.pageSize ?? DEFAULT_PAGE_SIZE
  // The super admin sees merchant users per merchant, below Fintara and bank users
  const layout = userListLayout({
    viewer: me?.userType,
    type: search.type,
    merchant: search.merchant,
  })
  const grouped = layout.others || layout.merchants
  const { data, isPending, isError, refetch } = useQuery({
    ...usersQueryOptions({
      type: search.type,
      merchant: search.merchant,
      branch: search.branch,
      outlet: search.outlet,
      withoutMerchants: grouped,
      page: search.page ?? 1,
      pageSize,
    }),
    // Wait for the session, so the super admin's first list is already without merchant users
    enabled: !!me && (!grouped || layout.others),
  })
  const { data: groups } = useQuery({ ...merchantGroupsQueryOptions, enabled: layout.merchants })
  const users = data?.items ?? []
  const page = data?.page ?? search.page ?? 1
  // Figures cover both lists when the super admin sees them grouped
  const listed = layout.others || !grouped ? (data?.total ?? 0) : 0
  const listedActive = layout.others || !grouped ? (data?.activeCount ?? 0) : 0
  const inGroups = layout.merchants ? (groups ?? []).reduce((n, g) => n + g.users, 0) : 0
  const activeInGroups = layout.merchants ? (groups ?? []).reduce((n, g) => n + g.active, 0) : 0
  const total = listed + inGroups
  const activeCount = listedActive + activeInGroups
  const hasFilters = !!search.type || !!search.merchant || !!search.branch || !!search.outlet
  // Branch and outlet: a merchant's own users, or Fintara's view of one merchant
  const placeFilter = (
    <PlaceFilter
      value={{ branch: search.branch, outlet: search.outlet }}
      onChange={(place) =>
        void navigate({ search: (prev) => ({ ...prev, ...place, page: undefined }) })
      }
      merchantId={ownMerchant ? undefined : search.merchant}
      enabled={!!ownMerchant || !!search.merchant}
    />
  )

  const createUser = useCreateUser()
  const updateUser = useUpdateUser()
  const changeRole = useChangeUserRole()
  const userCommand = useUserCommand()
  const resetPassword = useResetPassword()
  const resetTwoFactor = useResetTwoFactor()
  const resendCredentials = useResendCredentials()

  const merchantFilter = search.merchant
    ? merchants.find((m) => m.id === search.merchant)
    : undefined

  const editing = dialog?.mode === 'edit' ? dialog.user : null

  // Duplicate usernames and emails are checked by the server and shown per field.
  // Type and organisation can't change after creation; the server ignores them on edit.
  const save = async (values: UserFormValues) => {
    try {
      if (editing) {
        // The role only sets what they may do; where they work is saved with the details
        if (
          editing.userType === 'merchant' &&
          values.roleCode &&
          values.roleCode !== editing.roleCode
        ) {
          await changeRole.mutateAsync({
            id: editing.id,
            roleCode: values.roleCode,
          })
        }
        await updateUser.mutateAsync({ id: editing.id, values })
        toast.success(`${editing.username} updated`)
      } else {
        const created = await createUser.mutateAsync(values)
        if (created.temporaryPassword === null) {
          // Emailed: the password is never shown here
          toast.success(`Credentials emailed to ${created.user.email}`)
        } else {
          setNewLogin({
            username: created.user.username,
            password: created.temporaryPassword,
            reset: false,
          })
        }
      }
      close()
    } catch (error) {
      return formErrorsFrom(error)
    }
  }

  const confirm = async () => {
    if (dialog?.mode !== 'confirm') return
    const { action, user } = dialog
    close()
    try {
      if (
        action === 'lock' ||
        action === 'unlock' ||
        action === 'activate' ||
        action === 'deactivate'
      ) {
        await userCommand.mutateAsync({ id: user.id, command: action })
      } else if (action === 'reset-password') {
        const result = await resetPassword.mutateAsync(user.id)
        setNewLogin({
          username: result.user.username,
          password: result.temporaryPassword,
          reset: true,
        })
      } else if (action === 'resend-credentials') {
        await resendCredentials.mutateAsync(user.id)
      } else {
        await resetTwoFactor.mutateAsync(user.id)
      }
      const done = DONE_TEXT[action](user.username)
      if (done) toast.success(done)
    } catch (error) {
      toast.error(formErrorsFrom(error).root ?? "That change couldn't be saved. Try again.")
    }
  }

  const ask = (action: ConfirmAction, user: ManagedUser) =>
    setDialog({ mode: 'confirm', action, user })

  const newUserButton = canCreate && (
    <Button onClick={() => setDialog({ mode: 'add' })}>
      <Plus /> New user
    </Button>
  )

  const confirmText = dialog?.mode === 'confirm' ? CONFIRM_TEXT[dialog.action] : null

  const rowActions: UserActions | undefined = hasRowActions
    ? {
        onEdit: canUpdate ? (user) => setDialog({ mode: 'edit', user }) : undefined,
        onToggleLock: canLock ? (user) => ask(user.locked ? 'unlock' : 'lock', user) : undefined,
        onToggleStatus: canDeactivate
          ? (user) => ask(user.status === 'active' ? 'deactivate' : 'activate', user)
          : undefined,
        onResetPassword: canResetPassword ? (user) => ask('reset-password', user) : undefined,
        onResetTwoFactor: canResetTwoFactor ? (user) => ask('reset-2fa', user) : undefined,
        // A fresh password, so the same permission as resetting one
        onResendCredentials: canResetPassword
          ? (user) => ask('resend-credentials', user)
          : undefined,
      }
    : undefined

  const clearFilters = () =>
    void navigate({
      search: (prev) => ({
        ...prev,
        type: undefined,
        merchant: undefined,
        branch: undefined,
        outlet: undefined,
        page: undefined,
      }),
    })

  return (
    <Page
      title="User management"
      figures={
        data || groups
          ? [
              { label: hasFilters ? 'Users shown' : 'Users', value: total },
              { label: 'Active', value: activeCount },
              ...(selected.size > 0 ? [{ label: 'Selected', value: selected.size }] : []),
            ]
          : undefined
      }
      toolbar={
        // A merchant's users are all one type: only their branches and outlets to filter by
        ownMerchant
          ? placeFilter
          : (total > 0 || hasFilters) && (
              <>
                <div className="w-full sm:w-48">
                  <Select
                    aria-label="User type"
                    value={search.type ?? ''}
                    onChange={(e) =>
                      void navigate({
                        search: (prev) => ({
                          ...prev,
                          type: parseOption(usersSearchSchema.shape.type, e.target.value),
                          page: undefined,
                        }),
                      })
                    }
                  >
                    <option value="">All user types</option>
                    {USER_TYPES.map((t) => (
                      <option key={t} value={t}>
                        {USER_TYPE_LABELS[t]}
                      </option>
                    ))}
                  </Select>
                </div>
                {search.merchant && (
                  <span className="inline-flex h-9 items-center gap-1 rounded-md bg-primary pr-1 pl-3 text-sm font-medium text-primary-foreground">
                    Users of {merchantFilter?.name ?? 'unknown merchant'}
                    <button
                      type="button"
                      aria-label="Show all users"
                      title="Show all users"
                      onClick={() =>
                        void navigate({
                          search: (prev) => ({
                            ...prev,
                            merchant: undefined,
                            branch: undefined,
                            outlet: undefined,
                            page: undefined,
                          }),
                        })
                      }
                      className="grid size-7 place-items-center rounded-sm hover:bg-white/20"
                    >
                      <X className="size-3.5" />
                    </button>
                  </span>
                )}
                {placeFilter}
              </>
            )
      }
      actions={newUserButton}
      flush
    >
      {isError ? (
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't load users"
          description="Check your connection, then try again."
          action={
            <Button variant="outline" onClick={() => void refetch()}>
              Try again
            </Button>
          }
        />
      ) : (
        <>
          {(!grouped || layout.others) && (
            <>
              {grouped && <SectionHeading>Fintara and bank users</SectionHeading>}
              <UsersTable
                users={users}
                loading={isPending}
                selected={selected}
                onSelectedChange={setSelected}
                currentUserId={me?.id}
                emptyAction={grouped ? undefined : newUserButton}
                onClearFilters={hasFilters ? clearFilters : undefined}
                actions={rowActions}
              />
              {(data?.total ?? 0) > 0 && (
                <div className="border-t border-border px-4 py-3">
                  <Pagination
                    page={page}
                    pageSize={pageSize}
                    total={data?.total ?? 0}
                    onPageChange={(p) =>
                      void navigate({ search: (prev) => ({ ...prev, page: p }) })
                    }
                    onPageSizeChange={(size) =>
                      void navigate({
                        search: (prev) => ({ ...prev, pageSize: size, page: undefined }),
                      })
                    }
                  />
                </div>
              )}
            </>
          )}
          {layout.merchants && (
            <>
              <SectionHeading>Merchants</SectionHeading>
              <MerchantUserGroups
                selected={selected}
                onSelectedChange={setSelected}
                currentUserId={me?.id}
                actions={rowActions}
                onOpenAll={(merchant) =>
                  void navigate({
                    search: (prev) => ({
                      ...prev,
                      merchant,
                      type: undefined,
                      branch: undefined,
                      outlet: undefined,
                      page: undefined,
                    }),
                  })
                }
              />
            </>
          )}
        </>
      )}

      <Dialog
        variant="sheet"
        open={dialog?.mode === 'add' || dialog?.mode === 'edit'}
        onClose={close}
        title={editing ? 'Edit user' : 'New user'}
        description={
          editing
            ? editing.username
            : 'They get a temporary password and choose their own the first time they sign in.'
        }
        className="max-w-xl"
      >
        <UserForm
          key={editing?.id ?? 'new'}
          isEdit={!!editing}
          ownMerchant={ownMerchant}
          presetMerchantId={search.merchant}
          isOwnAccount={editing?.id === me?.id}
          canChangeStatus={!editing || canDeactivate}
          credentialEmailAvailable={me?.credentialEmailAvailable ?? false}
          defaultValues={
            editing
              ? {
                  ...editing,
                  middleName: editing.middleName ?? '',
                  bankId: editing.bankId ?? '',
                  merchantId: editing.merchantId ?? '',
                  roleCode: editing.roleCode ?? '',
                  branchId: editing.branchId ?? '',
                  outletId: editing.outletId ?? '',
                }
              : undefined
          }
          submitLabel={editing ? 'Save changes' : 'Create user'}
          onSubmit={save}
          onCancel={close}
        />
      </Dialog>

      <ConfirmDialog
        open={dialog?.mode === 'confirm'}
        onClose={close}
        onConfirm={() => void confirm()}
        title={confirmText?.title ?? ''}
        description={
          dialog?.mode === 'confirm' && confirmText
            ? confirmText.description(dialog.user.username)
            : ''
        }
        confirmLabel={confirmText?.label ?? ''}
        tone={confirmText?.tone}
      />

      <TemporaryPasswordDialog
        login={newLogin}
        onClose={() => setNewLogin(null)}
        {...(newLogin?.reset && {
          title: 'Password reset',
          description: "Share this temporary password with the user. It won't be shown again.",
        })}
      />
    </Page>
  )
}

/** A heading between the user lists when the super admin sees them grouped */
function SectionHeading({ children }: { children: string }) {
  return (
    <h2 className="border-b border-border bg-surface-sunken px-4 py-2 text-xs font-semibold text-muted [&:not(:first-child)]:border-t">
      {children}
    </h2>
  )
}
