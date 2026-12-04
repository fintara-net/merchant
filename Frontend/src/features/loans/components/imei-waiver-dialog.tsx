import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { Dialog } from '@/components/ui/dialog'
import { imeiWaiverText } from '../labels'

/** The store agrees to sell without the IMEI and to pay Fintara's commission directly */
export function ImeiWaiverDialog({
  open,
  merchantName,
  productLocks,
  onClose,
  onAgree,
}: {
  open: boolean
  merchantName: string
  /** The product can be locked if EMIs are missed */
  productLocks: boolean
  onClose: () => void
  onAgree: (text: string) => void
}) {
  const [agreed, setAgreed] = useState(false)
  const text = imeiWaiverText(merchantName)
  const close = () => {
    setAgreed(false)
    onClose()
  }

  return (
    <Dialog
      open={open}
      onClose={close}
      title="Continue without the IMEI?"
      description="The phone is sold without its IMEI number being recorded."
      footer={
        <>
          <Button variant="outline" onClick={close}>
            Cancel
          </Button>
          <Button
            disabled={!agreed}
            onClick={() => {
              setAgreed(false)
              onAgree(text)
            }}
          >
            Agree and continue
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-4">
        {productLocks && (
          <p className="rounded-md bg-warning-soft p-3 text-sm text-warning">
            This phone can be locked if EMIs are missed, but only with its IMEI.
          </p>
        )}
        <label className="flex cursor-pointer items-start gap-3">
          <Checkbox
            className="mt-0.5"
            checked={agreed}
            onChange={(e) => setAgreed(e.target.checked)}
          />
          <span className="text-sm">{text}</span>
        </label>
      </div>
    </Dialog>
  )
}
