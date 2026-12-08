import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import {
  createMemoryHistory,
  createRootRoute,
  createRouter,
  RouterProvider,
} from '@tanstack/react-router'
import { describe, expect, it } from 'vitest'
import type { Application } from '../types'
import { SettlementPanel } from './settlement-panel'

/** Only what the panel reads */
const booked = {
  id: 'a1',
  reference: 'LA-1001',
  booking: { deliveryInvoiceNo: 'DOI-1001' },
  settlement: null,
} as unknown as Application

async function renderPanel(app: Application, canSettle: boolean) {
  const root = createRootRoute({
    component: () => <SettlementPanel app={app} settlementPaisa={500000} canSettle={canSettle} />,
  })
  const router = createRouter({
    routeTree: root,
    history: createMemoryHistory({ initialEntries: ['/'] }),
  })
  render(
    <QueryClientProvider client={new QueryClient()}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )
  // The router renders after a tick
  await screen.findByRole('heading', { level: 2 })
}

describe('SettlementPanel', () => {
  it('shows the settle form to users with Add on Digital Lending', async () => {
    await renderPanel(booked, true)

    expect(screen.getByRole('button', { name: /^Settle / })).toBeInTheDocument()
    expect(screen.queryByText('Awaiting settlement')).not.toBeInTheDocument()
  })

  it('never shows the settle form to users who can only view', async () => {
    await renderPanel(booked, false)

    expect(screen.getByText('Awaiting settlement')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^Settle / })).not.toBeInTheDocument()
    expect(screen.queryByText('VAT Bill')).not.toBeInTheDocument()
  })
})
