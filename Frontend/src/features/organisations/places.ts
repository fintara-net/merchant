import { queryOptions, useQuery } from '@tanstack/react-query'
import { z } from 'zod'
import { api } from '@/lib/api-client'

/** Where a user works: the whole merchant, one branch (and its outlets) or one outlet */
export const PLACE_LEVELS = ['merchant', 'branch', 'outlet'] as const
export type PlaceLevel = (typeof PLACE_LEVELS)[number]

const outletSchema = z.object({ id: z.string(), name: z.string() })
const branchSchema = z.object({ id: z.string(), name: z.string(), outlets: z.array(outletSchema) })

/**
 * The branches and outlets the signed-in user may see (the server cuts the tree to where they
 * work): a merchant-wide user gets all of their merchant's, a user at a branch that branch, a user
 * at an outlet that outlet. Fintara names the merchant.
 */
export const placesSchema = z.object({
  level: z.enum(PLACE_LEVELS),
  branchId: z.string().nullable(),
  outletId: z.string().nullable(),
  branches: z.array(branchSchema),
})

export type Places = z.infer<typeof placesSchema>
export type PlaceOption = z.infer<typeof outletSchema>

export const placeKeys = {
  all: ['organisation-places'] as const,
  of: (merchantId?: string) => [...placeKeys.all, merchantId ?? 'own'] as const,
}

export const placesQueryOptions = (merchantId?: string) =>
  queryOptions({
    queryKey: placeKeys.of(merchantId),
    queryFn: ({ signal }) =>
      api.get('/organisation/places', placesSchema, { query: { merchantId }, signal }),
    staleTime: 5 * 60_000,
  })

/** The caller's own merchant's places (merchant users), or the named merchant's (Fintara). */
export function usePlaces(merchantId?: string, enabled = true) {
  return useQuery({ ...placesQueryOptions(merchantId), enabled }).data
}

export interface PlaceFilterOptions {
  showBranch: boolean
  showOutlet: boolean
  branches: PlaceOption[]
  /** The chosen branch's outlets, or every outlet when no branch is chosen */
  outlets: PlaceOption[]
  /** What a branch or outlet manager is fixed to, to show instead of a picker */
  fixed: string | null
}

/** What the branch/outlet filter offers this user, given the branch they picked. */
export function placeFilterOf(
  places: Places | undefined,
  branch: string | undefined,
): PlaceFilterOptions {
  const branches = places?.branches ?? []
  const none: PlaceFilterOptions = {
    showBranch: false,
    showOutlet: false,
    branches: [],
    outlets: [],
    fixed: null,
  }
  if (branches.length === 0 || !places) return none

  const own = branches.find((b) => b.id === places.branchId)
  if (places.level === 'outlet') {
    const outlet = own?.outlets.find((o) => o.id === places.outletId)
    return { ...none, fixed: own && outlet ? `${own.name} · ${outlet.name}` : null }
  }
  if (places.level === 'branch') {
    return {
      ...none,
      showOutlet: (own?.outlets.length ?? 0) > 0,
      outlets: own?.outlets ?? [],
      fixed: own?.name ?? null,
    }
  }
  const chosen = branches.find((b) => b.id === branch)
  return {
    ...none,
    showBranch: true,
    showOutlet: branches.some((b) => b.outlets.length > 0),
    branches: branches.map(({ id, name }) => ({ id, name })),
    outlets: chosen ? chosen.outlets : branches.flatMap((b) => b.outlets),
  }
}

/**
 * Where a loan is sold: an outlet manager's own (the server fills it in), otherwise the user picks
 * one of the outlets they see. Merchants without outlets pick nothing.
 */
export function saleOutletsOf(places: Places | undefined): {
  choose: boolean
  outlets: { id: string; label: string }[]
  fixed: string | null
} {
  if (!places) return { choose: false, outlets: [], fixed: null }
  if (places.level === 'outlet') {
    return { choose: false, outlets: [], fixed: placeFilterOf(places, undefined).fixed }
  }
  const outlets = places.branches.flatMap((b) =>
    b.outlets.map((o) => ({ id: o.id, label: `${b.name} · ${o.name}` })),
  )
  return { choose: outlets.length > 0, outlets, fixed: null }
}
