import { zodResolver } from '@hookform/resolvers/zod'
import { Controller, useForm } from 'react-hook-form'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { Field } from '@/components/ui/field'
import { FormActions } from '@/components/ui/form-actions'
import { FormError } from '@/components/ui/form-error'
import { Input } from '@/components/ui/input'
import { applyFormErrors, type FormErrors } from '@/lib/form-errors'
import { cn } from '@/lib/utils'
import {
  canHoldAction,
  canHoldArea,
  roleFormSchema,
  toggleAction,
  toggleArea,
  type PermissionArea,
  type Role,
  type RoleFormInput,
  type RoleFormValues,
  type RolePermissions,
} from '../schemas'

interface RoleFormProps {
  /** The role being edited or viewed; omit to create one */
  role?: Role
  areas: PermissionArea[]
  /** Shows the role without letting anything change */
  readOnly?: boolean
  submitLabel: string
  /** Saves; resolves to errors from the server (e.g. a duplicate name) when it fails */
  onSubmit: (values: RoleFormValues) => Promise<FormErrors | void>
  onCancel: () => void
}

export function RoleForm({
  role,
  areas,
  readOnly = false,
  submitLabel,
  onSubmit,
  onCancel,
}: RoleFormProps) {
  const form = useForm<RoleFormInput, unknown, RoleFormValues>({
    resolver: zodResolver(roleFormSchema),
    defaultValues: {
      name: role?.name ?? '',
      description: role?.description ?? '',
      permissions: role?.permissions ?? {},
    },
  })
  const { errors, isSubmitting } = form.formState

  return (
    <form
      noValidate
      className="flex flex-col gap-5"
      onSubmit={form.handleSubmit(async (values) => {
        const failure = await onSubmit(values)
        if (failure) applyFormErrors(form.setError, failure)
      })}
    >
      <Field id="role-name" label="Role name" error={errors.name}>
        <Input
          id="role-name"
          autoFocus={!readOnly}
          readOnly={readOnly}
          autoComplete="off"
          placeholder="Enter role name"
          aria-invalid={!!errors.name}
          {...form.register('name')}
        />
      </Field>

      <Field id="role-description" label="Description" optional error={errors.description}>
        <Input
          id="role-description"
          readOnly={readOnly}
          autoComplete="off"
          placeholder="Enter what this role is for"
          aria-invalid={!!errors.description}
          {...form.register('description')}
        />
      </Field>

      <Controller
        control={form.control}
        name="permissions"
        render={({ field }) => (
          <fieldset className="flex flex-col gap-3">
            <legend className="float-left w-full text-sm font-semibold">Permissions</legend>
            {role?.appliesTo === 'fintara' && (
              // The backend gives the super admin everything (EffectivePermissionsResolver)
              <p className="rounded-md border border-border bg-accent px-3 py-2 text-xs text-muted">
                The Super Admin always has full access, so Fintara can never be locked out. The
                ticks below are kept for reference and don&rsquo;t limit it.
              </p>
            )}
            {areas.map((area) => (
              <PermissionAreaCard
                key={area.code}
                area={area}
                permissions={field.value}
                // Only the Super Admin role can hold areas that show every organisation, and the
                // Bank role only what bank users can use
                disabled={readOnly || !canHoldArea(role, area)}
                restricted={
                  readOnly || canHoldArea(role, area)
                    ? null
                    : role?.appliesTo === 'bank'
                      ? 'Not used by banks'
                      : 'Fintara staff only'
                }
                canHold={(key) => canHoldAction(role, area, key)}
                onChange={field.onChange}
              />
            ))}
            {errors.permissions && (
              <p className="text-xs font-medium text-danger">
                {String(errors.permissions.message)}
              </p>
            )}
          </fieldset>
        )}
      />

      <FormError message={errors.root?.message} />

      <FormActions>
        <Button variant="outline" onClick={onCancel}>
          {readOnly ? 'Close' : 'Cancel'}
        </Button>
        {!readOnly && (
          <Button type="submit" loading={isSubmitting}>
            {submitLabel}
          </Button>
        )}
      </FormActions>
    </form>
  )
}

interface PermissionAreaCardProps {
  area: PermissionArea
  permissions: RolePermissions
  disabled: boolean
  /** Why this role can't have the area, or null when it can */
  restricted: string | null
  /** Whether this role may hold one of the area's actions */
  canHold: (actionKey: string) => boolean
  onChange: (permissions: RolePermissions) => void
}

function PermissionAreaCard({
  area,
  permissions,
  disabled,
  restricted,
  canHold,
  onChange,
}: PermissionAreaCardProps) {
  const ticked = permissions[area.code] ?? []
  const allTicked = ticked.length === area.actions.length
  // "Select all" would tick actions this role can't hold
  const canHoldAll = area.actions.every((action) => canHold(action.key))
  const headingId = `role-area-${area.code}`

  return (
    <div
      role="group"
      aria-labelledby={headingId}
      className={cn('rounded-md border border-border', restricted && 'bg-surface-sunken')}
    >
      <div className="flex items-center justify-between gap-3 border-b border-rule px-3 py-2">
        <span id={headingId} className="text-sm font-semibold">
          {area.name}
        </span>
        {restricted ? (
          <span className="text-xs text-muted">{restricted}</span>
        ) : (
          !disabled &&
          canHoldAll &&
          area.actions.length > 1 && (
            <label className="flex cursor-pointer items-center gap-2 text-xs text-muted">
              <Checkbox
                checked={allTicked}
                indeterminate={ticked.length > 0 && !allTicked}
                onChange={(e) => onChange(toggleArea(permissions, area, e.target.checked))}
              />
              Select all
            </label>
          )
        )}
      </div>
      <div className="grid gap-x-4 gap-y-2.5 p-3 sm:grid-cols-2">
        {area.actions.map((action) => {
          const off = disabled || !canHold(action.key)
          return (
            <label
              key={action.key}
              className={cn(
                'flex items-center gap-2 text-sm',
                off ? 'cursor-not-allowed text-muted' : 'cursor-pointer',
              )}
            >
              <Checkbox
                checked={ticked.includes(action.key)}
                disabled={off}
                onChange={(e) =>
                  onChange(toggleAction(permissions, area, action.key, e.target.checked))
                }
              />
              {action.label}
            </label>
          )
        })}
      </div>
    </div>
  )
}
