import { z } from 'zod'
import {
  api,
  ApiError,
  clearSession,
  ensureSession,
  NetworkError,
  refreshSession,
  setSession,
  setStepUpHandler,
  TWO_FACTOR_REQUIRED,
} from './api-client'

const json = (status: number, body?: unknown) =>
  new Response(body === undefined ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })

const tokens = (accessToken: string, minutes = 15) => ({
  accessToken,
  expiresAt: new Date(Date.now() + minutes * 60_000).toISOString(),
})

const authHeader = (call: unknown[]) =>
  new Headers((call[1] as RequestInit).headers).get('Authorization')

const path = (call: unknown[]) => new URL(String(call[0])).pathname

const fetchMock = vi.fn<typeof fetch>()

beforeEach(() => {
  clearSession()
  fetchMock.mockReset()
  vi.stubGlobal('fetch', fetchMock)
})

afterEach(() => {
  vi.unstubAllGlobals()
  setStepUpHandler(null)
})

describe('api client session handling', () => {
  it('sends the access token with requests', async () => {
    setSession(tokens('token-1'))
    fetchMock.mockResolvedValueOnce(json(200, { ok: true }))

    await api.get('/me', z.object({ ok: z.boolean() }))

    expect(authHeader(fetchMock.mock.calls[0]!)).toBe('Bearer token-1')
  })

  it('refreshes once and retries when a request gets 401', async () => {
    setSession(tokens('old'))
    fetchMock
      .mockResolvedValueOnce(json(401, { message: 'expired' }))
      .mockResolvedValueOnce(json(200, tokens('new')))
      .mockResolvedValueOnce(json(200, { ok: true }))

    await api.get('/me', z.object({ ok: z.boolean() }))

    expect(fetchMock.mock.calls.map(path)).toEqual([
      '/api/v1/me',
      '/api/v1/auth/refresh',
      '/api/v1/me',
    ])
    expect(authHeader(fetchMock.mock.calls[2]!)).toBe('Bearer new')
  })

  it('shares one refresh between parallel callers', async () => {
    fetchMock.mockResolvedValue(json(200, tokens('new')))

    await Promise.all([refreshSession(), refreshSession(), ensureSession()])

    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('refreshes before sending when the token is about to expire', async () => {
    setSession(tokens('old', 0.1))
    fetchMock
      .mockResolvedValueOnce(json(200, tokens('new')))
      .mockResolvedValueOnce(json(200, { ok: true }))

    await api.get('/me', z.object({ ok: z.boolean() }))

    expect(fetchMock.mock.calls.map(path)).toEqual(['/api/v1/auth/refresh', '/api/v1/me'])
  })

  it('reports 401 when the refresh cookie is no longer valid', async () => {
    vi.useFakeTimers()
    fetchMock.mockResolvedValue(json(401, { message: 'Invalid or expired refresh token.' }))

    const result = ensureSession().catch((e: unknown) => e)
    await vi.runAllTimersAsync()
    const error = await result

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).status).toBe(401)
    // Tried twice: the second attempt covers two tabs refreshing at once
    expect(fetchMock).toHaveBeenCalledTimes(2)
    vi.useRealTimers()
  })

  it('turns a failed connection into a NetworkError', async () => {
    fetchMock.mockRejectedValueOnce(new TypeError('Failed to fetch'))

    await expect(api.post('/auth/login', null, { body: {} })).rejects.toBeInstanceOf(NetworkError)
  })
})

describe('a change that needs a recent 2FA check', () => {
  const needsCode = (enrolled = true) =>
    json(403, {
      message: 'Enter a code from your authenticator app to continue.',
      code: TWO_FACTOR_REQUIRED,
      enrolled,
    })
  const ok = z.object({ ok: z.boolean() })

  beforeEach(() => setSession(tokens('token-1')))

  it('asks for a code, then sends the change again', async () => {
    const handler = vi.fn().mockResolvedValue(true)
    setStepUpHandler(handler)
    fetchMock.mockResolvedValueOnce(needsCode()).mockResolvedValueOnce(json(200, { ok: true }))

    await expect(api.post('/brands', ok, { body: { name: 'Apple' } })).resolves.toEqual({
      ok: true,
    })

    expect(handler).toHaveBeenCalledWith({ enrolled: true })
    expect(fetchMock.mock.calls.map(path)).toEqual(['/api/v1/brands', '/api/v1/brands'])
    expect((fetchMock.mock.calls[1]![1] as RequestInit).body).toBe('{"name":"Apple"}')
  })

  it('tells the prompt when 2FA still has to be set up', async () => {
    const handler = vi.fn().mockResolvedValue(true)
    setStepUpHandler(handler)
    fetchMock.mockResolvedValueOnce(needsCode(false)).mockResolvedValueOnce(json(200, { ok: true }))

    await api.post('/brands', ok)

    expect(handler).toHaveBeenCalledWith({ enrolled: false })
  })

  it('sends the change again with the token from setting up 2FA', async () => {
    setStepUpHandler(async () => {
      setSession(tokens('token-after-setup'))
      return true
    })
    fetchMock.mockResolvedValueOnce(needsCode(false)).mockResolvedValueOnce(json(200, { ok: true }))

    await api.post('/brands', ok)

    expect(authHeader(fetchMock.mock.calls[1]!)).toBe('Bearer token-after-setup')
  })

  it('several changes at once share one prompt', async () => {
    let finish: (verified: boolean) => void = () => undefined
    const handler = vi.fn(() => new Promise<boolean>((resolve) => (finish = resolve)))
    setStepUpHandler(handler)
    fetchMock
      .mockResolvedValueOnce(needsCode())
      .mockResolvedValueOnce(needsCode())
      // A body can be read once: each retry gets its own response
      .mockImplementation(() => Promise.resolve(json(200, { ok: true })))

    const both = Promise.all([api.post('/brands', ok), api.put('/brands/1', ok)])
    await vi.waitFor(() => expect(handler).toHaveBeenCalled())
    finish(true)

    await expect(both).resolves.toHaveLength(2)
    expect(handler).toHaveBeenCalledTimes(1)
  })

  it('cancelling the prompt fails the change with the server message', async () => {
    setStepUpHandler(() => Promise.resolve(false))
    fetchMock.mockResolvedValueOnce(needsCode())

    const error = await api.post('/brands', ok).catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect((error as ApiError).status).toBe(403)
    expect((error as ApiError).message).toBe(
      'Enter a code from your authenticator app to continue.',
    )
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('asks only once: a second refusal is returned as an error', async () => {
    const handler = vi.fn().mockResolvedValue(true)
    setStepUpHandler(handler)
    fetchMock.mockResolvedValueOnce(needsCode()).mockResolvedValueOnce(needsCode())

    await expect(api.post('/brands', ok)).rejects.toBeInstanceOf(ApiError)
    expect(handler).toHaveBeenCalledTimes(1)
  })

  it('leaves other refusals alone', async () => {
    const handler = vi.fn()
    setStepUpHandler(handler)
    fetchMock.mockResolvedValueOnce(json(403, { message: 'You do not have permission.' }))

    await expect(api.post('/brands', ok)).rejects.toMatchObject({ status: 403 })
    expect(handler).not.toHaveBeenCalled()
  })
})
