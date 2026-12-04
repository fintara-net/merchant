import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { SquarePen, Trash2 } from 'lucide-react'
import { describe, expect, it, vi } from 'vitest'
import { Filter } from './filter'
import { IconAction } from './icon-action'

describe('IconAction', () => {
  it('names itself for screen readers and hover, and runs on click', async () => {
    const user = userEvent.setup()
    const onClick = vi.fn()
    render(<IconAction label="Edit Apple iPhone 16" icon={SquarePen} onClick={onClick} />)

    const button = screen.getByRole('button', { name: 'Edit Apple iPhone 16' })
    expect(button).toHaveAttribute('title', 'Edit Apple iPhone 16')
    expect(button).toHaveClass('text-muted')
    await user.click(button)
    expect(onClick).toHaveBeenCalledOnce()
  })

  it('shows danger actions in red', () => {
    render(<IconAction label="Delete" icon={Trash2} danger onClick={() => undefined} />)
    expect(screen.getByRole('button', { name: 'Delete' })).toHaveClass('text-danger')
  })

  it('still explains a disabled action on hover, and can’t be clicked', async () => {
    const user = userEvent.setup()
    const onClick = vi.fn()
    const why = 'Mobile phones has 3 products, so it can’t be deleted'
    render(<IconAction label={why} icon={Trash2} danger disabled onClick={onClick} />)

    const button = screen.getByRole('button', { name: why })
    expect(button).toBeDisabled()
    expect(button).not.toHaveAttribute('title')
    expect(button.parentElement).toHaveAttribute('title', why)
    await user.click(button)
    expect(onClick).not.toHaveBeenCalled()
  })
})

describe('Filter', () => {
  it('labels the control inside it', () => {
    render(
      <Filter id="filter-brand" label="Brand">
        <select id="filter-brand">
          <option>All Brands</option>
        </select>
      </Filter>,
    )
    expect(screen.getByLabelText('Brand')).toHaveDisplayValue('All Brands')
  })
})
