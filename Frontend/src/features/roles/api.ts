import { queryOptions, useMutation, useQueryClient } from '@tanstack/react-query'
import { z } from 'zod'
import { api } from '@/lib/api-client'
import { permissionAreaSchema, roleSchema, type RoleFormValues } from './schemas'

export const roleKeys = {
  all: ['roles'] as const,
  list: () => [...roleKeys.all, 'list'] as const,
  catalogue: () => [...roleKeys.all, 'catalogue'] as const,
}

export const rolesQueryOptions = queryOptions({
  queryKey: roleKeys.list(),
  queryFn: ({ signal }) => api.get('/roles', z.array(roleSchema), { signal }),
})

/** Every permission a role can be given */
export const permissionCatalogueQueryOptions = queryOptions({
  queryKey: roleKeys.catalogue(),
  queryFn: ({ signal }) =>
    api.get('/roles/permission-catalogue', z.array(permissionAreaSchema), { signal }),
  staleTime: Infinity,
})

function useInvalidateRoles() {
  const queryClient = useQueryClient()
  return () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: roleKeys.list() }),
      // The role dropdown and role names in User management
      queryClient.invalidateQueries({ queryKey: ['users'] }),
    ])
}

export function useSaveRole() {
  const invalidate = useInvalidateRoles()
  return useMutation({
    mutationFn: ({ id, values }: { id?: string; values: RoleFormValues }) =>
      id
        ? api.put(`/roles/${id}`, roleSchema, { body: values })
        : api.post('/roles', roleSchema, { body: values }),
    onSuccess: invalidate,
  })
}

export function useSetRoleActive() {
  const invalidate = useInvalidateRoles()
  return useMutation({
    mutationFn: ({ id, active }: { id: string; active: boolean }) =>
      api.post(`/roles/${id}/${active ? 'activate' : 'deactivate'}`, roleSchema),
    onSuccess: invalidate,
  })
}

export function useDeleteRole() {
  const invalidate = useInvalidateRoles()
  return useMutation({
    mutationFn: (id: string) => api.delete(`/roles/${id}`, null),
    onSuccess: invalidate,
  })
}
