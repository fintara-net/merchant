import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { BankSelect } from './bank-select'
import { SearchSelect } from './search-select'

function Products() {
  const [value, setValue] = useState('')
  return (
    <>
      <p>Outside</p>
      <SearchSelect
        id="product"
        label="Product"
        value={value}
        onChange={setValue}
        searchPlaceholder="Search products"
        options={[
          { value: 'ip-16', label: 'Apple iPhone 16' },
          { value: 'sm-a56', label: 'Samsung Galaxy A56' },
        ]}
      />
    </>
  )
}

function Banks() {
  const [value, setValue] = useState('')
  return (
    <>
      <p>Outside</p>
      <BankSelect
        id="bank"
        banks={[{ id: 'BANK001', code: 'SIDDNPKA', name: 'Siddhartha Bank' }]}
        value={value}
        onChange={setValue}
        placeholder="Choose the customer’s bank"
      />
    </>
  )
}

describe('dropdowns close when you click outside them', () => {
  it.each([
    ['product picker', Products, 'Search products'],
    ['bank picker', Banks, 'Search banks'],
  ])(
    'the %s stays open for clicks inside and closes for clicks outside',
    async (_, Picker, search) => {
      const user = userEvent.setup()
      render(<Picker />)

      await user.click(screen.getByRole('button'))
      expect(screen.getByRole('listbox')).toBeInTheDocument()

      await user.click(screen.getByPlaceholderText(search))
      expect(screen.getByRole('listbox')).toBeInTheDocument()

      await user.click(screen.getByText('Outside'))
      expect(screen.queryByRole('listbox')).toBeNull()
    },
  )
})
