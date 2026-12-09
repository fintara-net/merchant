import { render, screen } from '@testing-library/react'
import {
  createMemoryHistory,
  createRootRoute,
  createRouter,
  RouterProvider,
} from '@tanstack/react-router'
import { beforeAll, describe, expect, it } from 'vitest'
import type { ApplicationListItem } from '../types'
import { ApplicationDetailsSheet } from './application-details-sheet'

// jsdom has no modal dialogs
beforeAll(() => {
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.open = true
  }
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.open = false
  }
})

/** Only what the sheet reads */
const item = (status: ApplicationListItem['status']) =>
  ({
    id: 'a1',
    reference: 'AP-1',
    createdAt: '2026-12-08T05:00:00Z',
    status,
    stageLabel: 'Booked',
    settledAt: status === 'SETTLED' ? '2026-12-08T06:00:00Z' : null,
    loanPaisa: 9_000_000,
    bank: { id: 'BANK001', code: 'SIDDNPKA', name: 'Siddhartha Bank' },
  }) as unknown as ApplicationListItem

async function renderSheet(application: ApplicationListItem, canOpen: boolean) {
  const root = createRootRoute({
    component: () => (
      <ApplicationDetailsSheet application={application} onClose={() => {}} canOpen={canOpen} />
    ),
  })
  const router = createRouter({
    routeTree: root,
    history: createMemoryHistory({ initialEntries: ['/'] }),
  })
  render(<RouterProvider router={router} />)
  await screen.findByText('Application details')
}

describe('ApplicationDetailsSheet', () => {
  it('lets read-only users view a settled loan’s settlement', async () => {
    await renderSheet(item('SETTLED'), false)

    expect(screen.getByRole('link', { name: /view settlement/i })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /open application/i })).not.toBeInTheDocument()
  })

  it('lets read-only users view a loan waiting for settlement, never settle it', async () => {
    await renderSheet(item('APPROVED'), false)

    expect(screen.getByRole('link', { name: /view settlement/i })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /^settle$/i })).not.toBeInTheDocument()
  })

  it('offers Settle and the application to users with Add', async () => {
    await renderSheet(item('APPROVED'), true)

    expect(screen.getByRole('link', { name: /^settle$/i })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /open application/i })).toBeInTheDocument()
  })

  it('names the branch and outlet the loan was sold at', async () => {
    await renderSheet(
      {
        ...item('APPROVED'),
        storeName: 'Kingsway Mobiles',
        outlet: { id: 'o1', name: 'Outlet A1', branchId: 'b1', branchName: 'Branch A' },
      },
      false,
    )
    expect(screen.getByText('Branch A · Outlet A1')).toBeInTheDocument()
  })
})
