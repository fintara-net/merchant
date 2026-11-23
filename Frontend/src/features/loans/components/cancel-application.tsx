import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { toast } from '@/components/ui/toast'
import { loansApi } from '../api'
import { errorMessage, type StepProps } from './step-props'

/** "Cancel application", with a confirmation */
export function CancelApplication({
  app,
  run,
  reload,
  label = 'Cancel application',
  description = 'The application is closed and can’t be continued. The customer can start a new one.',
  size = 'sm',
  className,
}: StepProps & {
  label?: string
  description?: string
  size?: 'sm' | 'md'
  /** e.g. a width when it shares a row with another button */
  className?: string
}) {
  const [open, setOpen] = useState(false)
  const [pending, setPending] = useState(false)

  const cancel = async () => {
    setPending(true)
    try {
      await run(() => loansApi.cancel(app.id))
      setOpen(false)
      toast.success(`${app.reference} cancelled`)
    } catch (error) {
      toast.error(errorMessage(error))
      void reload()
    } finally {
      setPending(false)
    }
  }

  return (
    <>
      <Button variant="danger" size={size} className={className} onClick={() => setOpen(true)}>
        {label}
      </Button>
      <ConfirmDialog
        open={open}
        onClose={() => setOpen(false)}
        onConfirm={() => void cancel()}
        title="Cancel this application?"
        description={description}
        confirmLabel="Yes, cancel"
        tone="danger"
        pending={pending}
      />
    </>
  )
}
