import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { BankSelect } from './bank-select'

const BANKS = [
  { id: 'BANK001', code: 'SIDDNPKA', name: 'Siddhartha Bank' },
  { id: 'BANK002', code: 'GBMLNPKA', name: 'Global IME Bank Ltd' },
  { id: 'BANK003', code: 'NABILNPKA', name: 'Nabil Bank Limited' },
]

function Picker({ blocked }: { blocked?: string }) {
  const [value, setValue] = useState('')
  return (
    <BankSelect
      id="bank"
      banks={BANKS}
      value={value}
      onChange={setValue}
      placeholder="Choose the customer’s bank"
      unavailable={(b) => (b.id === blocked ? 'Didn’t approve the last application' : null)}
    />
  )
}

describe('BankSelect', () => {
  it('lists the banks with their logos and picks one on click', async () => {
    const user = userEvent.setup()
    render(<Picker />)
    const field = screen.getByRole('combobox')
    expect(field).toHaveTextContent('Choose the customer’s bank')

    await user.click(field)
    const options = screen.getAllByRole('option')
    expect(options).toHaveLength(3)
    // Siddhartha and Nabil have logo files; Global IME shows its initials
    expect(options[0]?.querySelector('img')).not.toBeNull()
    expect(options[1]).toHaveTextContent('GIB')

    await user.click(screen.getByRole('option', { name: /Nabil Bank Limited/ }))
    expect(screen.queryByRole('listbox')).toBeNull()
    expect(field).toHaveTextContent('Nabil Bank Limited')
  })

  it('works from the keyboard and skips a bank that can’t be picked', async () => {
    const user = userEvent.setup()
    render(<Picker blocked="BANK002" />)
    screen.getByRole('combobox').focus()

    await user.keyboard('{ArrowDown}') // opens on Siddhartha
    await user.keyboard('{ArrowDown}') // skips Global IME (blocked) to Nabil
    await user.keyboard('{Enter}')
    expect(screen.getByRole('combobox')).toHaveTextContent('Nabil Bank Limited')

    await user.keyboard('{ArrowDown}')
    expect(screen.getByRole('option', { name: /Global IME/ })).toHaveAttribute(
      'aria-disabled',
      'true',
    )
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('listbox')).toBeNull()
  })
})
