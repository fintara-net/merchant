import { afterEach, describe, expect, it, vi } from 'vitest'
import { copyText } from './copy-text'

afterEach(() => vi.unstubAllGlobals())

describe('copyText', () => {
  it('uses the clipboard API on HTTPS', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined)
    vi.stubGlobal('isSecureContext', true)
    vi.stubGlobal('navigator', { clipboard: { writeText } })

    expect(await copyText('ABC123')).toBe(true)
    expect(writeText).toHaveBeenCalledWith('ABC123')
  })

  it('falls back to the copy command on plain http and leaves nothing behind', async () => {
    vi.stubGlobal('isSecureContext', false)
    const exec = vi.fn().mockReturnValue(true)
    document.execCommand = exec

    expect(await copyText('ABC123')).toBe(true)
    expect(exec).toHaveBeenCalledWith('copy')
    expect(document.querySelector('textarea')).toBeNull()
  })

  it('reports failure when the browser refuses to copy', async () => {
    vi.stubGlobal('isSecureContext', false)
    document.execCommand = vi.fn().mockReturnValue(false)

    expect(await copyText('ABC123')).toBe(false)
  })
})
