import { CircleCheck } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { Input, Label } from '@/components/ui/input'
import { loansApi } from '../api'
import { rs } from '../format'
import { CancelApplication } from './cancel-application'
import { Notice, StepCard, StepIcon } from './step-ui'
import { errorMessage, type StepProps } from './step-props'

/** The QR part is paid; the store collects the cash and confirms it */
export function CashStep(props: StepProps) {
  const { app, run, reload } = props
  const dp = app.downPayment
  const [receipt, setReceipt] = useState('')
  const [confirmed, setConfirmed] = useState(false)
  const [errors, setErrors] = useState<string[]>([])
  const [busy, setBusy] = useState(false)

  if (!dp) return null

  const confirm = async () => {
    const problems: string[] = []
    if (!receipt.trim()) problems.push('Enter the cash receipt number.')
    if (!confirmed) problems.push('Tick the box to confirm the cash was received.')
    setErrors(problems)
    if (problems.length) return
    setBusy(true)
    try {
      await run(() => loansApi.confirmCash(app.id, receipt.trim()))
    } catch (err) {
      setErrors([errorMessage(err)])
      setBusy(false)
      void reload()
    }
  }

  return (
    <StepCard narrow>
      <StepIcon tone="success">
        <CircleCheck />
      </StepIcon>
      <h2 className="text-xl font-semibold">
        {rs(dp.qrPaisa)} received from the customer’s account
      </h2>
      <p className="text-sm text-muted">
        {dp.mode === 'CASH'
          ? 'Account verified. Please collect the down payment in cash from the customer.'
          : 'Please collect the balance of the down payment in cash from the customer.'}
      </p>
      <p className="rounded-md bg-brand-gradient px-4 py-2 text-2xl font-semibold text-white tabular-nums">
        {rs(dp.cashPaisa)} in cash
      </p>

      <div className="flex w-full max-w-md flex-col gap-3 text-left">
        <div className="flex flex-col gap-1.5">
          <Label htmlFor="cash-receipt">Cash receipt no.</Label>
          <Input
            id="cash-receipt"
            value={receipt}
            maxLength={40}
            placeholder="e.g. R-1204"
            autoComplete="off"
            onChange={(e) => setReceipt(e.target.value)}
          />
        </div>
        <label className="flex items-start gap-2 text-sm">
          <Checkbox
            className="mt-0.5"
            checked={confirmed}
            onChange={(e) => setConfirmed(e.target.checked)}
          />
          <span>I have received {rs(dp.cashPaisa)} in cash from the customer.</span>
        </label>
        {errors.length > 0 && <Notice tone="danger">{errors.join(' ')}</Notice>}
        {/* One row: cancel 35%, confirm 65% */}
        <div className="grid grid-cols-[35fr_65fr] gap-2">
          <CancelApplication
            {...props}
            size="md"
            className="w-full"
            label="Cancel application"
            description="The application is closed and the bank refunds the mobile banking payment."
          />
          <Button className="w-full" onClick={() => void confirm()} loading={busy}>
            Confirm cash received
          </Button>
        </div>
      </div>
    </StepCard>
  )
}
