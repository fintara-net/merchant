import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import type { DiscountKind } from '../format'
import { DiscountField } from './discount-field'

function Field() {
  const [enabled, setEnabled] = useState(false)
  const [kind, setKind] = useState<DiscountKind>('amount')
  const [text, setText] = useState('')
  return (
    <DiscountField
      enabled={enabled}
      onEnabledChange={setEnabled}
      kind={kind}
      onKindChange={setKind}
      text={text}
      onTextChange={setText}
      paisa={0}
      error={null}
    />
  )
}

describe('DiscountField', () => {
  it('asks for the figure only once a kind of discount is chosen', async () => {
    const user = userEvent.setup()
    render(<Field />)
    const choice = screen.getByRole('combobox', { name: 'Discount' })
    expect(choice).toHaveValue('none')
    expect(screen.queryByRole('textbox')).toBeNull()

    await user.selectOptions(choice, 'Amount (Rs.)')
    await user.type(screen.getByRole('textbox', { name: 'Discount amount' }), '500')
    expect(screen.getByRole('textbox')).toHaveValue('500')

    await user.selectOptions(choice, 'Percentage (%)')
    expect(screen.getByRole('textbox', { name: 'Discount percentage' })).toBeInTheDocument()

    await user.selectOptions(choice, 'No discount')
    expect(screen.queryByRole('textbox')).toBeNull()
  })
})
