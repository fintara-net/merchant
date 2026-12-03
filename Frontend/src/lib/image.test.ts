import { describe, expect, it } from 'vitest'
import { blobFromDataUrl, fitWithin } from './image'

describe('images', () => {
  it('never enlarges and keeps the shape', () => {
    expect(fitWithin(4000, 3000, 800)).toEqual({ width: 800, height: 600 })
    expect(fitWithin(300, 200, 800)).toEqual({ width: 300, height: 200 })
  })

  it('turns a data URL back into the same bytes', async () => {
    const blob = blobFromDataUrl('data:image/webp;base64,UklGRg==')
    expect(blob.type).toBe('image/webp')
    expect([...new Uint8Array(await blob.arrayBuffer())]).toEqual([0x52, 0x49, 0x46, 0x46])
  })
})
