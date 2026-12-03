import { ImagePlus, LoaderCircle, RefreshCw, Trash2 } from 'lucide-react'
import { useState, type DragEvent } from 'react'
import { Button, buttonVariants } from '@/components/ui/button'
import { IMAGE_ACCEPT, ImageError, shrinkImage } from '@/lib/image'
import { cn } from '@/lib/utils'

/** Drop or choose a product photo; it is shrunk in the browser before it's kept */
export function ProductImageInput({
  id,
  value,
  onChange,
  invalid = false,
  disabled = false,
}: {
  id: string
  value: string | undefined
  onChange: (imageUrl: string | undefined) => void
  invalid?: boolean
  disabled?: boolean
}) {
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [over, setOver] = useState(false)
  const locked = disabled || busy

  const pick = async (file: File | undefined) => {
    if (!file) return
    setBusy(true)
    setError(null)
    try {
      onChange(await shrinkImage(file))
    } catch (e) {
      setError(
        e instanceof ImageError ? e.message : 'This image couldn’t be used. Try another one.',
      )
    } finally {
      setBusy(false)
    }
  }

  const onDrop = (e: DragEvent) => {
    e.preventDefault()
    setOver(false)
    if (!locked) void pick(e.dataTransfer.files[0])
  }

  return (
    <div className="flex flex-col gap-1.5">
      {value ? (
        <div className="flex items-center gap-4 rounded-lg border border-border p-3">
          <img
            src={value}
            alt="Product"
            className="size-24 shrink-0 rounded-md border border-border bg-white object-contain"
          />
          <div className="flex flex-wrap gap-2">
            <label
              htmlFor={id}
              aria-disabled={locked || undefined}
              className={cn(
                buttonVariants({ variant: 'outline', size: 'sm' }),
                locked ? 'pointer-events-none opacity-50' : 'cursor-pointer',
              )}
            >
              {busy ? (
                <LoaderCircle aria-hidden className="animate-spin" />
              ) : (
                <RefreshCw aria-hidden />
              )}
              Replace
            </label>
            <Button
              variant="danger-outline"
              size="sm"
              disabled={locked}
              onClick={() => {
                setError(null)
                onChange(undefined)
              }}
            >
              <Trash2 aria-hidden />
              Remove
            </Button>
          </div>
        </div>
      ) : (
        <label
          htmlFor={id}
          onDragOver={(e) => {
            e.preventDefault()
            if (!locked) setOver(true)
          }}
          onDragLeave={() => setOver(false)}
          onDrop={onDrop}
          className={cn(
            'flex flex-col items-center gap-2 rounded-lg border-2 border-dashed px-4 py-6 text-center transition-colors',
            locked ? 'cursor-not-allowed opacity-60' : 'cursor-pointer hover:bg-primary-soft',
            over
              ? 'border-primary bg-primary-soft'
              : error || invalid
                ? 'border-danger'
                : 'border-border',
          )}
        >
          <span className="grid size-11 place-items-center rounded-full bg-primary-soft text-primary">
            {busy ? (
              <LoaderCircle aria-hidden className="size-5 animate-spin" />
            ) : (
              <ImagePlus aria-hidden className="size-5" />
            )}
          </span>
          <span className="font-semibold">
            {busy ? 'Preparing the image…' : 'Drop an image here, or choose one'}
          </span>
          <span className="text-sm text-muted">JPG, PNG or WebP, up to 5 MB</span>
        </label>
      )}
      <input
        id={id}
        type="file"
        accept={IMAGE_ACCEPT}
        disabled={locked}
        className="sr-only"
        aria-invalid={error || invalid ? true : undefined}
        onChange={(e) => {
          void pick(e.target.files?.[0])
          e.target.value = ''
        }}
      />
      {error && (
        <p role="alert" className="text-xs font-medium text-danger">
          {error}
        </p>
      )}
    </div>
  )
}
