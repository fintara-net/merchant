import { QueryClient, QueryObserver } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

const server = vi.hoisted(() => ({
  stage: 'DOWN_PAYMENT_PENDING',
  listCalls: 0,
  down: false,
}))
vi.mock('./applications-api', () => ({
  applicationsApi: {
    getApplication: (id: string) => Promise.resolve({ id, stage: server.stage }),
    listApplications: () => {
      server.listCalls += 1
      return server.down
        ? Promise.reject(new Error('down'))
        : Promise.resolve({ items: [{ id: 'a1', stage: server.stage }], total: 1 })
    },
  },
}))
const {
  applicationQueryOptions,
  applicationsQueryOptions,
  emiSalesQueryOptions,
  loanKeys,
  loanSettlementsQueryOptions,
  loanSummaryQueryOptions,
} = await import('./api')

/** The options the screens' defaults have in the app (lib/query-client) */
const newClient = () =>
  new QueryClient({
    defaultOptions: { queries: { staleTime: 30_000, refetchOnWindowFocus: false, retry: false } },
  })

describe('sales the server books by itself', () => {
  let client: QueryClient

  beforeEach(() => {
    vi.useFakeTimers()
    client = newClient()
    client.mount()
    Object.assign(server, { stage: 'DOWN_PAYMENT_PENDING', listCalls: 0, down: false })
  })
  afterEach(() => {
    client.unmount()
    client.clear()
    vi.useRealTimers()
  })

  it.each([
    ['the applications', applicationsQueryOptions({ page: 1 })],
    ['the summary', loanSummaryQueryOptions()],
    ['the settlements', loanSettlementsQueryOptions({ range: 'today' })],
    ['the EMI sales', emiSalesQueryOptions()],
  ])('refresh %s every 30 seconds, and on coming back to the tab', (_, options) => {
    expect(options).toMatchObject({ refetchInterval: 30_000, refetchOnWindowFocus: true })
  })

  it('show in an open list without a reload', async () => {
    const list = new QueryObserver(client, applicationsQueryOptions({ page: 1 }))
    const close = list.subscribe(() => undefined)
    await vi.advanceTimersByTimeAsync(0)
    expect(list.getCurrentResult().data?.items[0]?.stage).toBe('DOWN_PAYMENT_PENDING')

    server.stage = 'BOOKED'
    await vi.advanceTimersByTimeAsync(30_000)

    expect(list.getCurrentResult().data?.items[0]?.stage).toBe('BOOKED')
    close()
  })

  it('keep the last list on screen when a refresh fails', async () => {
    const list = new QueryObserver(client, applicationsQueryOptions({ page: 1 }))
    const close = list.subscribe(() => undefined)
    await vi.advanceTimersByTimeAsync(0)

    server.down = true
    await vi.advanceTimersByTimeAsync(30_000)

    const { data, isError, isLoadingError } = list.getCurrentResult()
    expect(server.listCalls).toBe(2)
    expect([data?.total, isError, isLoadingError]).toEqual([1, true, false])
    close()
  })

  it('make the lists refresh once the waiting QR screen sees the payment', async () => {
    const key = applicationsQueryOptions({ page: 1 }).queryKey
    await client.fetchQuery(applicationsQueryOptions({ page: 1 }))
    const screen = new QueryObserver(client, applicationQueryOptions('a1'))
    const close = screen.subscribe(() => undefined)
    await vi.advanceTimersByTimeAsync(3000)
    expect(client.getQueryState(key)?.isInvalidated).toBe(false)

    server.stage = 'BOOKED'
    await vi.advanceTimersByTimeAsync(3000)

    expect(client.getQueryData(loanKeys.application('a1'))).toMatchObject({ stage: 'BOOKED' })
    expect(client.getQueryState(key)?.isInvalidated).toBe(true)
    close()
  })
})
