import { FileText, Paperclip, Wand2 } from 'lucide-react'
import { useId, type ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { FormActions } from '@/components/ui/form-actions'
import { Label } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { cn } from '@/lib/utils'
import { DOCUMENT_ACCEPT, documentFromFile, type DocumentValue } from '../onboarding'

// Building blocks shared by the onboarding steps.

/** Sample data is for trying the flow locally; it never shows in a production build */
const canFillSample = import.meta.env.DEV

interface StepFooterProps {
  /** Goes to the previous step without saving */
  onBack?: () => void
  saving?: boolean
  /** Onboarding is finished: the step can only be read, so the footer just moves on */
  readOnly?: boolean
  onNext?: () => void
  /** Fills the step with made-up details (development only) */
  onFillSample?: () => void
  submitLabel?: string
}

/** Back, Save and continue, and (in development) Fill with sample data */
export function StepFooter({
  onBack,
  saving = false,
  readOnly = false,
  onNext,
  onFillSample,
  submitLabel = 'Save and continue',
}: StepFooterProps) {
  return (
    <FormActions>
      {canFillSample && onFillSample && !readOnly && (
        <Button variant="ghost" className="sm:mr-auto" onClick={onFillSample}>
          <Wand2 /> Fill with sample data
        </Button>
      )}
      {onBack && (
        <Button variant="outline" onClick={onBack}>
          Back
        </Button>
      )}
      {readOnly ? (
        onNext && <Button onClick={onNext}>Next</Button>
      ) : (
        <Button type="submit" loading={saving}>
          {submitLabel}
        </Button>
      )}
    </FormActions>
  )
}

/** A titled group of fields inside a step */
export function FormSection({
  title,
  aside,
  children,
  className,
}: {
  title: string
  /** Shown on the right of the title, e.g. a count or a remove button */
  aside?: ReactNode
  children: ReactNode
  className?: string
}) {
  return (
    <section className={cn('rounded-md border border-border p-4', className)}>
      <div className="mb-3 flex items-center justify-between gap-3">
        <h3 className="text-sm font-semibold">{title}</h3>
        {aside}
      </div>
      <div className="flex flex-col gap-4">{children}</div>
    </section>
  )
}

/** Disables every field inside when the step is read-only */
export function StepFields({ readOnly, children }: { readOnly: boolean; children: ReactNode }) {
  return (
    <fieldset disabled={readOnly} className="m-0 flex min-w-0 flex-col gap-5 border-0 p-0">
      {children}
    </fieldset>
  )
}

/** "How many?" as a dropdown, e.g. the number of shareholders */
export function CountSelect({
  id,
  label,
  value,
  min,
  max,
  onChange,
}: {
  id: string
  label: string
  value: number
  min: number
  max: number
  onChange: (count: number) => void
}) {
  return (
    <div className="flex flex-col gap-1.5 sm:w-56">
      <Label htmlFor={id}>{label}</Label>
      <Select id={id} value={value} onChange={(e) => onChange(Number(e.target.value))}>
        {Array.from({ length: max - min + 1 }, (_, i) => min + i).map((n) => (
          <option key={n} value={n}>
            {n}
          </option>
        ))}
      </Select>
    </div>
  )
}

const formatSize = (bytes: number) =>
  bytes >= 1024 * 1024
    ? `${(bytes / (1024 * 1024)).toFixed(1)} MB`
    : `${Math.max(1, Math.round(bytes / 1024))} KB`

/**
 * Picks a PDF, JPG or PNG. Only the file's name, type and size are saved: the file itself
 * isn't uploaded until file storage is set up, and the hint says so.
 */
export function FileField({
  label,
  value,
  onChange,
  error,
  disabled = false,
}: {
  label: string
  value: DocumentValue | null
  onChange: (value: DocumentValue | null) => void
  error?: string
  disabled?: boolean
}) {
  const id = useId()

  // A wrong type or size is reported by the step's form rules when it's saved
  const pick = (file: File | undefined) => {
    if (file) onChange(documentFromFile(file))
  }

  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      <div
        className={cn(
          'flex items-center gap-3 rounded-md border border-dashed px-3 py-2.5',
          error ? 'border-danger' : 'border-border',
        )}
      >
        {value ? (
          <FileText className="size-5 shrink-0 text-primary" aria-hidden />
        ) : (
          <Paperclip className="size-5 shrink-0 text-muted" aria-hidden />
        )}
        <span className="min-w-0 flex-1 text-sm">
          {value ? (
            <>
              <span className="block truncate font-medium" title={value.fileName}>
                {value.fileName}
              </span>
              <span className="block text-xs text-muted">
                {value.sizeBytes > 0 ? formatSize(value.sizeBytes) : 'Empty file'}
              </span>
            </>
          ) : (
            <span className="text-muted">PDF, JPG or PNG, up to 5 MB</span>
          )}
        </span>
        <label
          htmlFor={id}
          className={cn(
            'inline-flex h-8 shrink-0 items-center rounded-md border border-border px-3 text-sm font-medium',
            disabled ? 'cursor-not-allowed opacity-60' : 'cursor-pointer hover:bg-accent',
          )}
        >
          {value ? 'Change' : 'Choose file'}
        </label>
        <input
          id={id}
          type="file"
          accept={DOCUMENT_ACCEPT}
          disabled={disabled}
          aria-invalid={!!error}
          className="sr-only"
          onChange={(e) => {
            pick(e.target.files?.[0])
            e.target.value = ''
          }}
        />
      </div>
      {error ? (
        <p className="text-xs font-medium text-danger">{error}</p>
      ) : (
        <p className="text-xs text-muted">Only the file's name and size are saved for now.</p>
      )}
    </div>
  )
}
