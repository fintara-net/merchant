import { zodResolver } from '@hookform/resolvers/zod'
import { ShieldAlert } from 'lucide-react'
import { Controller, useForm, useWatch } from 'react-hook-form'
import { Button } from '@/components/ui/button'
import { FormActions } from '@/components/ui/form-actions'
import { FormError } from '@/components/ui/form-error'
import { applyFormErrors, type FormErrors } from '@/lib/form-errors'
import { Field } from '@/components/ui/field'
import { Input, Label } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { Switch } from '@/components/ui/switch'
import { useQuery } from '@tanstack/react-query'
import { issuingBanksQueryOptions } from '@/features/issuing-banks'
import { merchantsQueryOptions } from '@/features/merchants'
import { useOrganisationOptions, usePlaces } from '@/features/organisations'
import { merchantRolesQueryOptions } from '../api'
import { useOrganisationName } from '../organisation'
import {
  CREATABLE_USER_TYPES,
  USER_TYPE_LABELS,
  userFormSchema,
  type UserFormInput,
  type UserFormValues,
} from '../schemas'

interface UserFormProps {
  defaultValues?: UserFormInput
  /** Username, user type and organisation can't change once created */
  isEdit?: boolean
  /** Set for a Merchant Admin: new users always join this merchant */
  ownMerchant?: { id: string; name: string }
  /** Starts a new user on this merchant (coming from a merchant's "Manage users") */
  presetMerchantId?: string
  /** People can't change their own role or deactivate themselves */
  isOwnAccount?: boolean
  /** False when the signed-in user's role can't activate or deactivate users */
  canChangeStatus?: boolean
  /** Email is set up on the server, so new users' details can be emailed */
  credentialEmailAvailable?: boolean
  submitLabel: string
  /** Saves; resolves to errors from the server (e.g. duplicates) when it fails */
  onSubmit: (values: UserFormValues) => Promise<FormErrors | void>
  onCancel: () => void
}

const EMPTY: UserFormInput = {
  username: '',
  firstName: '',
  middleName: '',
  lastName: '',
  phoneNumber: '',
  email: '',
  userType: 'bank',
  bankId: '',
  merchantId: '',
  status: 'active',
}

export function UserForm({
  defaultValues,
  isEdit = false,
  ownMerchant,
  presetMerchantId,
  isOwnAccount = false,
  canChangeStatus = true,
  credentialEmailAvailable = false,
  submitLabel,
  onSubmit,
  onCancel,
}: UserFormProps) {
  // Only the super admin picks an organisation, and only active ones can get new users
  const canPickOrganisation = !isEdit && !ownMerchant
  const { data: banks = [] } = useQuery({
    ...issuingBanksQueryOptions,
    enabled: canPickOrganisation,
  })
  const activeBanks = banks.filter((b) => b.status === 'active')
  const { data: merchants = [] } = useQuery({
    ...merchantsQueryOptions,
    enabled: canPickOrganisation,
  })
  const activeMerchants = merchants.filter((m) => m.status === 'active')
  const organisationName = useOrganisationName()
  // A merchant user adds users to its own merchant or to a merchant it onboarded
  const { merchants: ownMerchants } = useOrganisationOptions()
  const startingMerchantId = ownMerchant?.id ?? presetMerchantId
  const form = useForm<UserFormInput, unknown, UserFormValues>({
    resolver: zodResolver(userFormSchema),
    defaultValues:
      defaultValues ??
      (startingMerchantId
        ? { ...EMPTY, userType: 'merchant', merchantId: startingMerchantId }
        : EMPTY),
  })
  const { errors, isSubmitting } = form.formState
  const [userType, bankId, merchantId, roleCode, branchId] = useWatch({
    control: form.control,
    name: ['userType', 'bankId', 'merchantId', 'roleCode', 'branchId'],
  })
  const canChooseRole = userType === 'merchant'
  const { data: merchantRoles = [] } = useQuery({
    ...merchantRolesQueryOptions,
    enabled: canChooseRole,
  })
  // Where the user works ("Works at") limits what they see, whatever their role. Only the
  // places the signed-in user reaches are offered; a branch or outlet manager can't place
  // anyone wider than themselves (the server checks the same).
  const places = usePlaces(merchantId || undefined, canChooseRole && !!merchantId)
  const branches = places?.branches ?? []
  const outlets = branches.find((b) => b.id === branchId)?.outlets ?? []
  const showWorksAt = canChooseRole && branches.length > 0
  const canBeMerchantWide = places?.level === 'merchant'
  const canBeBranchWide = places?.level !== 'outlet'

  return (
    <form
      noValidate
      className="flex flex-col gap-5"
      onSubmit={form.handleSubmit(async (values) => {
        const branchId = showWorksAt ? values.branchId : ''
        const outletId = branchId ? values.outletId : ''
        if (showWorksAt && !branchId && !canBeMerchantWide) {
          form.setError('branchId', { message: 'Choose a branch you look after' })
          return
        }
        if (showWorksAt && branchId && !outletId && !canBeBranchWide) {
          form.setError('outletId', { message: 'Choose an outlet you look after' })
          return
        }
        const errors = await onSubmit({ ...values, branchId, outletId })
        if (errors) applyFormErrors(form.setError, errors)
      })}
    >
      <div className="grid gap-4 sm:grid-cols-3">
        <Field id="user-first-name" label="First name" error={errors.firstName}>
          <Input
            id="user-first-name"
            autoFocus
            autoComplete="off"
            placeholder="Enter first name"
            aria-invalid={!!errors.firstName}
            {...form.register('firstName')}
          />
        </Field>
        <Field id="user-middle-name" label="Middle name" optional error={errors.middleName}>
          <Input
            id="user-middle-name"
            autoComplete="off"
            placeholder="Enter middle name"
            aria-invalid={!!errors.middleName}
            {...form.register('middleName')}
          />
        </Field>
        <Field id="user-last-name" label="Last name" error={errors.lastName}>
          <Input
            id="user-last-name"
            autoComplete="off"
            placeholder="Enter last name"
            aria-invalid={!!errors.lastName}
            {...form.register('lastName')}
          />
        </Field>
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        <Field id="user-username" label="Username" error={errors.username}>
          <Input
            id="user-username"
            readOnly={isEdit}
            autoComplete="off"
            placeholder="Enter username"
            aria-invalid={!!errors.username}
            {...form.register('username')}
          />
        </Field>
        <Field id="user-phone" label="Phone number" error={errors.phoneNumber}>
          <Input
            id="user-phone"
            type="tel"
            inputMode="numeric"
            maxLength={10}
            placeholder="Enter phone number"
            aria-invalid={!!errors.phoneNumber}
            {...form.register('phoneNumber')}
          />
        </Field>
        <div className="sm:col-span-2">
          <Field id="user-email" label="Email" error={errors.email}>
            <Input
              id="user-email"
              type="email"
              placeholder="Enter email address"
              aria-invalid={!!errors.email}
              {...form.register('email')}
            />
          </Field>
        </div>

        {isEdit ? (
          // Type and organisation are fixed once created, so a user can't be
          // moved to another bank and see its data
          <>
            <Field id="user-type" label="User type" hint="Can't be changed after creation.">
              <Input id="user-type" readOnly value={USER_TYPE_LABELS[userType]} />
            </Field>
            <Field id="user-organisation" label="Organisation">
              <Input
                id="user-organisation"
                readOnly
                value={organisationName({ userType, bankId, merchantId })}
              />
            </Field>
          </>
        ) : ownMerchant ? (
          <div className="sm:col-span-2">
            {ownMerchants.length > 1 ? (
              <Field id="user-merchant" label="Merchant" error={errors.merchantId}>
                <Select
                  id="user-merchant"
                  aria-invalid={!!errors.merchantId}
                  {...form.register('merchantId')}
                >
                  {ownMerchants.map((m) => (
                    <option key={m.id} value={m.id}>
                      {m.name}
                    </option>
                  ))}
                </Select>
              </Field>
            ) : (
              <Field id="user-organisation" label="Merchant">
                <Input id="user-organisation" readOnly value={ownMerchant.name} />
              </Field>
            )}
          </div>
        ) : (
          <>
            <Field id="user-type" label="User type" error={errors.userType}>
              <Select id="user-type" {...form.register('userType')}>
                {CREATABLE_USER_TYPES.map((t) => (
                  <option key={t} value={t}>
                    {USER_TYPE_LABELS[t]}
                  </option>
                ))}
              </Select>
            </Field>

            {userType === 'bank' && (
              <Field id="user-bank" label="Issuing bank" error={errors.bankId}>
                <Select id="user-bank" aria-invalid={!!errors.bankId} {...form.register('bankId')}>
                  <option value="">Select a bank</option>
                  {activeBanks.map((b) => (
                    <option key={b.id} value={b.id}>
                      {b.name}
                    </option>
                  ))}
                </Select>
              </Field>
            )}

            {userType === 'merchant' && (
              <Field id="user-merchant" label="Merchant" error={errors.merchantId}>
                <Select
                  id="user-merchant"
                  aria-invalid={!!errors.merchantId}
                  {...form.register('merchantId')}
                >
                  <option value="">Select a merchant</option>
                  {activeMerchants.map((m) => (
                    <option key={m.id} value={m.id}>
                      {m.name}
                    </option>
                  ))}
                </Select>
              </Field>
            )}

            {userType === 'super-admin' && (
              <div className="flex gap-2 self-end rounded-md bg-warning-soft p-3 text-xs text-warning">
                <ShieldAlert className="size-4 shrink-0" />
                Full access to all banks, merchants and users.
              </div>
            )}
          </>
        )}

        {canChooseRole && (
          <div className="sm:col-span-2">
            <Field
              id="user-role"
              label="Role"
              error={errors.roleCode}
              hint={
                isOwnAccount
                  ? "You can't change your own role."
                  : merchantRoles.find((r) => r.code === roleCode)?.description
              }
            >
              <Controller
                control={form.control}
                name="roleCode"
                render={({ field }) => (
                  <Select
                    id="user-role"
                    aria-invalid={!!errors.roleCode}
                    disabled={isOwnAccount || merchantRoles.length === 0}
                    {...field}
                  >
                    <option value="">Select a role</option>
                    {merchantRoles.map((r) => (
                      <option key={r.code} value={r.code}>
                        {r.name}
                      </option>
                    ))}
                  </Select>
                )}
              />
            </Field>
          </div>
        )}

        {showWorksAt && (
          <p className="-mb-2 text-sm font-medium sm:col-span-2">
            Works at
            <span className="ml-2 font-normal text-muted">
              {isOwnAccount
                ? "You can't change where you work."
                : 'Limits what this user sees. Leave as is for the whole merchant.'}
            </span>
          </p>
        )}
        {showWorksAt && (
          <Field id="user-branch" label="Branch" error={errors.branchId}>
            <Controller
              control={form.control}
              name="branchId"
              render={({ field }) => (
                <Select
                  id="user-branch"
                  aria-invalid={!!errors.branchId}
                  disabled={isOwnAccount}
                  {...field}
                  // Another branch's outlet doesn't apply
                  onChange={(e) => {
                    field.onChange(e.target.value)
                    form.setValue('outletId', '')
                  }}
                >
                  <option value="">
                    {canBeMerchantWide ? 'Whole merchant' : 'Select a branch'}
                  </option>
                  {branches.map((b) => (
                    <option key={b.id} value={b.id}>
                      {b.name}
                    </option>
                  ))}
                </Select>
              )}
            />
          </Field>
        )}
        {showWorksAt && (
          <Field id="user-outlet" label="Outlet" error={errors.outletId}>
            <Select
              id="user-outlet"
              aria-invalid={!!errors.outletId}
              disabled={isOwnAccount || !branchId}
              {...form.register('outletId')}
            >
              <option value="">
                {!branchId
                  ? 'Choose a branch first'
                  : canBeBranchWide
                    ? 'Whole branch'
                    : 'Select an outlet'}
              </option>
              {outlets.map((o) => (
                <option key={o.id} value={o.id}>
                  {o.name}
                </option>
              ))}
            </Select>
          </Field>
        )}
      </div>

      <Controller
        control={form.control}
        name="status"
        render={({ field }) => (
          <div className="flex items-center justify-between gap-4 rounded-md border border-border p-4">
            <div>
              <Label htmlFor="user-status">Active</Label>
              <p className="mt-0.5 text-xs text-muted">Inactive users can't sign in.</p>
            </div>
            <Switch
              id="user-status"
              disabled={isOwnAccount || !canChangeStatus}
              checked={field.value === 'active'}
              onCheckedChange={(on) => field.onChange(on ? 'active' : 'inactive')}
            />
          </div>
        )}
      />

      {!isEdit && (
        <Controller
          control={form.control}
          name="emailCredentials"
          render={({ field }) => (
            <div className="flex items-center justify-between gap-4 rounded-md border border-border p-4">
              <div>
                <Label htmlFor="user-email-credentials">Email credentials to user</Label>
                <p className="mt-0.5 text-xs text-muted">
                  {credentialEmailAvailable
                    ? "We'll email the username and a temporary password. You won't see the password."
                    : "Email isn't set up on this server, so you'll see the password once instead."}
                </p>
                {errors.emailCredentials && (
                  <p className="mt-1 text-xs text-danger">{errors.emailCredentials.message}</p>
                )}
              </div>
              <Switch
                id="user-email-credentials"
                disabled={!credentialEmailAvailable}
                checked={credentialEmailAvailable && (field.value ?? false)}
                onCheckedChange={field.onChange}
              />
            </div>
          )}
        />
      )}

      <FormError message={errors.root?.message} />

      <FormActions>
        <Button variant="outline" onClick={onCancel}>
          Cancel
        </Button>
        <Button type="submit" loading={isSubmitting}>
          {submitLabel}
        </Button>
      </FormActions>
    </form>
  )
}
