import { useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { Plus } from 'lucide-react'
import { useDeferredValue, useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { Dialog } from '@/components/ui/dialog'
import { SearchInput } from '@/components/ui/search-input'
import { toast } from '@/components/ui/toast'
import { PERMISSIONS, requirePermission, usePermissions } from '@/features/permissions'
import {
  permissionCatalogueQueryOptions,
  RoleForm,
  RolesTable,
  rolesQueryOptions,
  useDeleteRole,
  useSaveRole,
  useSetRoleActive,
  type Role,
  type RoleFormValues,
} from '@/features/roles'
import { formErrorsFrom } from '@/lib/form-errors'

export const Route = createFileRoute('/_app/roles/')({
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.ROLES_READ),
  loader: ({ context }) =>
    Promise.all([
      context.queryClient.ensureQueryData(rolesQueryOptions),
      context.queryClient.ensureQueryData(permissionCatalogueQueryOptions),
    ]),
  component: RolesPage,
})

type DialogState =
  | { mode: 'add' }
  | { mode: 'edit'; role: Role }
  | { mode: 'view'; role: Role }
  | { mode: 'confirm'; action: 'activate' | 'deactivate' | 'delete'; role: Role }
  | null

const CONFIRM_TEXT = {
  activate: {
    title: 'Activate role?',
    description: (name: string) => `${name} can be given to users again.`,
    label: 'Activate',
    tone: 'primary',
    done: (name: string) => `${name} activated`,
  },
  deactivate: {
    title: 'Deactivate role?',
    description: (name: string) => `${name} can't be given to users until it's activated again.`,
    label: 'Deactivate',
    tone: 'danger',
    done: (name: string) => `${name} deactivated`,
  },
  delete: {
    title: 'Delete role?',
    description: (name: string) => `${name} will be permanently removed.`,
    label: 'Delete',
    tone: 'danger',
    done: (name: string) => `${name} deleted`,
  },
} as const

function RolesPage() {
  const { data: roles } = useSuspenseQuery(rolesQueryOptions)
  const { data: areas } = useSuspenseQuery(permissionCatalogueQueryOptions)
  const { can } = usePermissions()
  const saveRole = useSaveRole()
  const setRoleActive = useSetRoleActive()
  const deleteRole = useDeleteRole()
  const [dialog, setDialog] = useState<DialogState>(null)
  const [query, setQuery] = useState('')
  const deferredQuery = useDeferredValue(query)
  const close = () => setDialog(null)

  const canCreate = can(PERMISSIONS.ROLES_CREATE)
  const canUpdate = can(PERMISSIONS.ROLES_UPDATE)
  const canDelete = can(PERMISSIONS.ROLES_DELETE)

  const needle = deferredQuery.trim().toLowerCase()
  const visible = roles.filter((role) => role.name.toLowerCase().includes(needle))

  const formRole = dialog?.mode === 'edit' || dialog?.mode === 'view' ? dialog.role : undefined
  const confirmText = dialog?.mode === 'confirm' ? CONFIRM_TEXT[dialog.action] : null

  const save = async (values: RoleFormValues) => {
    try {
      await saveRole.mutateAsync({ id: formRole?.id, values })
      toast.success(formRole ? `${values.name} updated` : `${values.name} created`)
      close()
    } catch (error) {
      return formErrorsFrom(error)
    }
  }

  const confirm = async () => {
    if (dialog?.mode !== 'confirm') return
    const { action, role } = dialog
    close()
    try {
      if (action === 'delete') await deleteRole.mutateAsync(role.id)
      else await setRoleActive.mutateAsync({ id: role.id, active: action === 'activate' })
      toast.success(CONFIRM_TEXT[action].done(role.name))
    } catch (error) {
      const failure = formErrorsFrom(error)
      toast.error(
        failure.fields.root ?? failure.root ?? "That change couldn't be saved. Try again.",
      )
    }
  }

  const addButton = canCreate && (
    <Button onClick={() => setDialog({ mode: 'add' })}>
      <Plus /> New role
    </Button>
  )

  return (
    <Page
      title="Roles"
      figures={[
        { label: 'Roles', value: roles.length },
        { label: 'Active', value: roles.filter((role) => role.isActive).length },
        { label: 'Custom', value: roles.filter((role) => !role.isBuiltIn).length },
      ]}
      toolbar={
        <SearchInput
          label="Search roles"
          placeholder="Search by role name"
          value={query}
          onChange={setQuery}
        />
      }
      actions={addButton}
      flush
    >
      <RolesTable
        roles={visible}
        areas={areas}
        emptyAction={addButton}
        onClearSearch={needle ? () => setQuery('') : undefined}
        actions={{
          onView: (role) => setDialog({ mode: 'view', role }),
          onEdit: canUpdate ? (role) => setDialog({ mode: 'edit', role }) : undefined,
          onToggleActive: canUpdate
            ? (role) =>
                setDialog({
                  mode: 'confirm',
                  action: role.isActive ? 'deactivate' : 'activate',
                  role,
                })
            : undefined,
          onDelete: canDelete
            ? (role) => setDialog({ mode: 'confirm', action: 'delete', role })
            : undefined,
        }}
      />

      <Dialog
        variant="sheet"
        open={dialog?.mode === 'add' || dialog?.mode === 'edit' || dialog?.mode === 'view'}
        onClose={close}
        title={dialog?.mode === 'view' ? 'Role permissions' : formRole ? 'Edit role' : 'New role'}
        description={formRole?.name ?? 'Custom roles can be given to merchant users.'}
        className="max-w-xl"
      >
        <RoleForm
          key={formRole?.id ?? 'new'}
          role={formRole}
          areas={areas}
          readOnly={dialog?.mode === 'view'}
          submitLabel={formRole ? 'Save changes' : 'Create role'}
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
          dialog?.mode === 'confirm' && confirmText ? confirmText.description(dialog.role.name) : ''
        }
        confirmLabel={confirmText?.label ?? ''}
        tone={confirmText?.tone}
      />
    </Page>
  )
}
