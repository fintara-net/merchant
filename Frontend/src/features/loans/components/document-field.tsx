import { FileText, Upload, X } from 'lucide-react'
import { useId, useState, type DragEvent } from 'react'
import { cn } from '@/lib/utils'

const ACCEPT = '.pdf,.jpg,.jpeg,.png'
const TYPES = ['application/pdf', 'image/jpeg', 'image/png']
const MAX_BYTES = 5 * 1024 * 1024

const formatSize = (bytes: number) =>
  bytes >= 1024 * 1024
    ? `${(bytes / (1024 * 1024)).toFixed(1)} MB`
    : `${Math.max(1, Math.round(bytes / 1024))} KB`

/** Why this file can't be used, or null when it's fine. `what` is e.g. "the VAT bill". */
function fileProblem(file: File, what: string): string | null {
  const typeOk =
    TYPES.includes(file.type) || /\.(pdf|jpe?g|png)$/i.test(file.name.trim().toLowerCase())
  if (!typeOk) return `Upload ${what} as a PDF, JPG or PNG.`
  if (file.size === 0) return `This file is empty. Choose ${what} again.`
  if (file.size > MAX_BYTES)
    return `${what.charAt(0).toUpperCase()}${what.slice(1)} must be 5 MB or smaller.`
  return null
}

/**
 * Drop or choose a document (PDF, JPG or PNG, up to 5 MB): the VAT bill, or the signed Delivery
 * Order Invoice. `title` heads the field; `what` names it in messages.
 */
export function DocumentField({
  title,
  what,
  file,
  onChange,
  disabled = false,
}: {
  title: string
  what: string
  file: File | null
  onChange: (file: File | null) => void
  disabled?: boolean
}) {
  const id = useId()
  const [error, setError] = useState<string | null>(null)
  const [over, setOver] = useState(false)

  const pick = (next: File | undefined) => {
    if (!next) return
    const problem = fileProblem(next, what)
    setError(problem)
    onChange(problem ? null : next)
  }
  const onDrop = (e: DragEvent) => {
    e.preventDefault()
    setOver(false)
    if (!disabled) pick(e.dataTransfer.files[0])
  }

  return (
    <div className="flex flex-col gap-1.5">
      <p className="text-sm font-semibold">{title}</p>
      {file ? (
        <div className="flex items-center gap-3 rounded-lg border border-border px-4 py-3">
          <span className="grid size-10 shrink-0 place-items-center rounded-md bg-brand-gradient text-white">
            <FileText aria-hidden className="size-5" />
          </span>
          <span className="min-w-0 flex-1">
            <span className="block truncate font-semibold" title={file.name}>
              {file.name}
            </span>
            <span className="block text-sm text-muted">{formatSize(file.size)}</span>
          </span>
          <button
            type="button"
            disabled={disabled}
            onClick={() => onChange(null)}
            aria-label={`Remove ${what}`}
            className="inline-flex size-8 shrink-0 cursor-pointer items-center justify-center rounded-md text-muted hover:bg-accent hover:text-foreground disabled:cursor-not-allowed"
          >
            <X aria-hidden className="size-4" />
          </button>
        </div>
      ) : (
        <label
          htmlFor={id}
          onDragOver={(e) => {
            e.preventDefault()
            if (!disabled) setOver(true)
          }}
          onDragLeave={() => setOver(false)}
          onDrop={onDrop}
          className={cn(
            'flex flex-col items-center gap-2 rounded-lg border-2 border-dashed px-4 py-8 text-center transition-colors',
            disabled ? 'cursor-not-allowed opacity-60' : 'cursor-pointer hover:bg-primary-soft',
            over ? 'border-primary bg-primary-soft' : error ? 'border-danger' : 'border-border',
          )}
        >
          <span className="grid size-11 place-items-center rounded-full bg-primary-soft text-primary">
            <Upload aria-hidden className="size-5" />
          </span>
          <span className="font-semibold">Drop the file here, or choose a file</span>
          <span className="text-sm text-muted">PDF, JPG or PNG, up to 5 MB</span>
        </label>
      )}
      <input
        id={id}
        type="file"
        accept={ACCEPT}
        disabled={disabled}
        className="sr-only"
        aria-label={title}
        aria-invalid={error ? true : undefined}
        onChange={(e) => {
          pick(e.target.files?.[0])
          e.target.value = ''
        }}
      />
      {error && (
        <p role="alert" className="text-sm font-medium text-danger">
          {error}
        </p>
      )}
    </div>
  )
}
