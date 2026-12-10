import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { z } from 'zod'
import { api } from '@/lib/api-client'
import {
  managedUserSchema,
  merchantRoleSchema,
  type UserFormValues,
  type UserType,
} from './schemas'

export interface UsersQuery {
  type?: UserType
  merchant?: string
  /** Users at this branch (its manager) and its outlets, or at this outlet */
  branch?: string
  outlet?: string
  /** Leave merchant users out: Fintara's User Management lists them per merchant */
  withoutMerchants?: boolean
  page: number
  pageSize: number
}

const usersPageSchema = z.object({
  items: z.array(managedUserSchema),
  page: z.number().int(),
  pageSize: z.number().int(),
  total: z.number().int(),
  /** Active, unlocked users across all pages */
  activeCount: z.number().int(),
})

export const userKeys = {
  all: ['users'] as const,
  list: (query: UsersQuery) => [...userKeys.all, 'list', query] as const,
  merchantRoles: () => [...userKeys.all, 'merchant-roles'] as const,
  merchantGroups: () => [...userKeys.all, 'merchant-groups'] as const,
}

const merchantGroupSchema = z.object({
  merchantId: z.string(),
  name: z.string(),
  code: z.string(),
  status: z.enum(['active', 'inactive']),
  /** All the merchant's users the signed-in user reaches */
  users: z.number().int(),
  /** Of those, the ones who can sign in now (active, not locked) */
  active: z.number().int(),
})
export type MerchantGroup = z.infer<typeof merchantGroupSchema>

/** Each merchant whose users the signed-in user reaches, with its user counts, by name */
export const merchantGroupsQueryOptions = queryOptions({
  queryKey: userKeys.merchantGroups(),
  queryFn: ({ signal }) => api.get('/users/merchants', z.array(merchantGroupSchema), { signal }),
})

/** The roles a merchant user can be given */
export const merchantRolesQueryOptions = queryOptions({
  queryKey: userKeys.merchantRoles(),
  queryFn: ({ signal }) =>
    api.get('/users/merchant-roles', z.array(merchantRoleSchema), { signal }),
  staleTime: Infinity,
})

/**
 * Bank and merchant users get only their own organisation's users; the backend decides
 * that from the signed-in user, whatever filters are sent.
 */
export const usersQueryOptions = (query: UsersQuery) =>
  queryOptions({
    queryKey: userKeys.list(query),
    queryFn: ({ signal }) =>
      api.get('/users', usersPageSchema, {
        signal,
        query: {
          type: query.type,
          merchant: query.merchant,
          branch: query.branch,
          outlet: query.outlet,
          withoutMerchants: query.withoutMerchants || undefined,
          page: query.page,
          pageSize: query.pageSize,
        },
      }),
    // Keep the current page on screen while the next one loads
    placeholderData: keepPreviousData,
  })

const createdUserSchema = z.object({
  user: managedUserSchema,
  /** Shown once to the admin; the backend keeps only its hash. Null when it was emailed */
  temporaryPassword: z.string().nullable(),
})
export type CreatedUser = z.infer<typeof createdUserSchema>

const resetUserSchema = z.object({ user: managedUserSchema, temporaryPassword: z.string() })

/** New temporary password for an existing user; they are signed out everywhere */
export function useResetPassword() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: (id: string) => api.post(`/users/${id}/reset-password`, resetUserSchema),
    onSuccess: invalidate,
  })
}

/** Emails a fresh temporary password (after the first email failed); the old one stops working */
export function useResendCredentials() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: (id: string) => api.post(`/users/${id}/resend-credentials`, managedUserSchema),
    onSuccess: invalidate,
  })
}

/** Removes the user's authenticator (lost phone); they set it up again at next sign-in */
export function useResetTwoFactor() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: (id: string) => api.post(`/users/${id}/reset-2fa`, managedUserSchema),
    onSuccess: invalidate,
  })
}

const detailsOf = (values: UserFormValues) => ({
  username: values.username,
  firstName: values.firstName,
  middleName: values.middleName || null,
  lastName: values.lastName,
  phoneNumber: values.phoneNumber,
  email: values.email,
  status: values.status,
  // Where a merchant user works; neither is the whole merchant
  branchId: values.branchId || null,
  outletId: values.outletId || null,
})

function useInvalidateUsers() {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: userKeys.all })
}

export function useCreateUser() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: (values: UserFormValues) =>
      api.post('/users', createdUserSchema, {
        body: {
          ...detailsOf(values),
          userType: values.userType,
          bankId: values.bankId || null,
          merchantId: values.merchantId || null,
          roleCode: values.roleCode || null,
          emailCredentials: values.emailCredentials,
        },
      }),
    onSuccess: invalidate,
  })
}

/** Type and organisation never change after creation, so they aren't sent */
export function useUpdateUser() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: ({ id, values }: { id: string; values: UserFormValues }) =>
      api.put(`/users/${id}`, managedUserSchema, { body: detailsOf(values) }),
    onSuccess: invalidate,
  })
}

/** Replaces a merchant user's role; it applies from their next action */
export function useChangeUserRole() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: ({ id, roleCode }: { id: string; roleCode: string }) =>
      api.put(`/users/${id}/role`, managedUserSchema, { body: { roleCode } }),
    onSuccess: invalidate,
  })
}

export type UserCommand = 'lock' | 'unlock' | 'activate' | 'deactivate'

export function useUserCommand() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: ({ id, command }: { id: string; command: UserCommand }) =>
      api.post(`/users/${id}/${command}`, managedUserSchema),
    onSuccess: invalidate,
  })
}
