import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useRef, useState } from 'react'
import { describe, expect, it, vi } from 'vitest'
import { useClickOutside } from './use-click-outside'

function Menu({ onOutside, startOpen = true }: { onOutside?: () => void; startOpen?: boolean }) {
  const ref = useRef<HTMLDivElement>(null)
  const [open, setOpen] = useState(startOpen)
  useClickOutside(ref, open, () => {
    onOutside?.()
    setOpen(false)
  })
  return (
    <>
      <button type="button" onClick={() => setOpen(true)}>
        Elsewhere
      </button>
      <div ref={ref}>
        <button type="button">Inside</button>
        {open && <p>Menu is open</p>}
      </div>
    </>
  )
}

describe('useClickOutside', () => {
  it('closes on a press outside, and not on one inside', async () => {
    const user = userEvent.setup()
    render(<Menu />)

    await user.click(screen.getByRole('button', { name: 'Inside' }))
    expect(screen.getByText('Menu is open')).toBeInTheDocument()

    await user.click(document.body)
    expect(screen.queryByText('Menu is open')).toBeNull()
  })

  it('does nothing while closed', async () => {
    const user = userEvent.setup()
    const onOutside = vi.fn()
    render(<Menu startOpen={false} onOutside={onOutside} />)

    await user.click(document.body)
    expect(onOutside).not.toHaveBeenCalled()
  })

  it('stops listening once closed', async () => {
    const user = userEvent.setup()
    const onOutside = vi.fn()
    render(<Menu onOutside={onOutside} />)

    await user.click(document.body)
    await user.click(document.body)
    expect(onOutside).toHaveBeenCalledTimes(1)
  })
})
