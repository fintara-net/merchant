import { describe, expect, it } from 'vitest'
import { placeFilterOf, placesSchema, saleOutletsOf, type Places } from './places'

const branchA = {
  id: 'a',
  name: 'Branch A',
  outlets: [
    { id: 'a1', name: 'Outlet A1' },
    { id: 'a2', name: 'Outlet A2' },
  ],
}
const outletA1 = { id: 'a1', name: 'Outlet A1' }

const tree: Places = placesSchema.parse({
  level: 'merchant',
  branchId: null,
  outletId: null,
  branches: [
    {
      id: 'a',
      name: 'Branch A',
      outlets: [
        { id: 'a1', name: 'Outlet A1' },
        { id: 'a2', name: 'Outlet A2' },
      ],
    },
    { id: 'b', name: 'Branch B', outlets: [{ id: 'b1', name: 'Outlet B1' }] },
  ],
})

describe('placeFilterOf', () => {
  it('lets a merchant-wide user pick any branch, then that branch’s outlets', () => {
    const all = placeFilterOf(tree, undefined)
    expect(all.branches.map((b) => b.name)).toEqual(['Branch A', 'Branch B'])
    expect(all.outlets.map((o) => o.name)).toEqual(['Outlet A1', 'Outlet A2', 'Outlet B1'])

    expect(placeFilterOf(tree, 'b').outlets.map((o) => o.name)).toEqual(['Outlet B1'])
  })

  it('gives a branch manager only an outlet picker', () => {
    const branch = placeFilterOf(
      { ...tree, level: 'branch', branchId: 'a', branches: [branchA] },
      undefined,
    )
    expect(branch.showBranch).toBe(false)
    expect(branch.showOutlet).toBe(true)
    expect(branch.fixed).toBe('Branch A')
  })

  it('shows an outlet manager their outlet, with nothing to pick', () => {
    const outlet = placeFilterOf(
      {
        level: 'outlet',
        branchId: 'a',
        outletId: 'a1',
        branches: [{ ...branchA, outlets: [outletA1] }],
      },
      undefined,
    )
    expect(outlet.showBranch || outlet.showOutlet).toBe(false)
    expect(outlet.fixed).toBe('Branch A · Outlet A1')
  })

  it('shows nothing for a merchant without branches', () => {
    const none = placeFilterOf({ ...tree, branches: [] }, undefined)
    expect(none.showBranch || none.showOutlet || none.fixed).toBeFalsy()
  })
})

describe('saleOutletsOf', () => {
  it('asks a merchant-wide user to choose among every outlet, named with its branch', () => {
    const sale = saleOutletsOf(tree)
    expect(sale.choose).toBe(true)
    expect(sale.outlets.map((o) => o.label)).toEqual([
      'Branch A · Outlet A1',
      'Branch A · Outlet A2',
      'Branch B · Outlet B1',
    ])
  })

  it('needs no choice from an outlet manager, or at a merchant without outlets', () => {
    const outlet = saleOutletsOf({
      level: 'outlet',
      branchId: 'a',
      outletId: 'a1',
      branches: [{ ...branchA, outlets: [outletA1] }],
    })
    expect(outlet).toEqual({ choose: false, outlets: [], fixed: 'Branch A · Outlet A1' })
    expect(saleOutletsOf({ ...tree, branches: [] }).choose).toBe(false)
    expect(saleOutletsOf(undefined).choose).toBe(false)
  })
})
