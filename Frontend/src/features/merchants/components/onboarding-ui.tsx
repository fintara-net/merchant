import { CircleAlert, Download, FileText, LoaderCircle, Paperclip, Wand2 } from 'lucide-react'
import {
  createContext,
  useCallback,
  useContext,
  useId,
  useMemo,
  useState,
  type ReactNode,
} from 'react'
import { Button } from '@/components/ui/button'
import { FormActions } from '@/components/ui/form-actions'
import { Label } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { formErrorsFrom } from '@/lib/form-errors'
import { cn } from '@/lib/utils'
import { downloadDocument, uploadDocument } from '../api'
import {
  DOCUMENT_ACCEPT,
  documentProblem,
  type DocumentKind,
  type DocumentValue,
} from '../onboarding'

// Building blocks shared by the onboarding steps.

/** Sample data is for trying the flow locally; it never shows in a production build */
const canFillSample = import.meta.env.DEV

// ── Files ─────────────────────────────────────────────────────

interface MerchantFiles {
  merchantId: string
  /** Some file is still uploading, so the step can't be saved yet */
  uploading: boolean
  /** Marks an upload as started; call the returned function when it ends */
  begin: () => () => void
}

const MerchantFilesContext = createContext<MerchantFiles | null>(null)

/** The merchant whose files the steps inside upload and download, and whether any is uploading */
export function MerchantFilesProvider({
  merchantId,
  children,
}: {
  merchantId: string
  children: ReactNode
}) {
  const [running, setRunning] = useState(0)
  const begin = useCallback(() => {
    setRunning((n) => n + 1)
    let ended = false
    return () => {
      if (ended) return
      ended = true
      setRunning((n) => n - 1)
    }
  }, [])
  const value = useMemo(
    () => ({ merchantId, uploading: running > 0, begin }),
    [merchantId, running, begin],
  )
  return <MerchantFilesContext.Provider value={value}>{children}</MerchantFilesContext.Provider>
}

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
  const uploading = useContext(MerchantFilesContext)?.uploading ?? false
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
        // Saving attaches the uploads, so it waits for them to finish
        <Button type="submit" loading={saving} disabled={uploading}>
          {uploading ? 'Uploading files…' : submitLabel}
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
 * Picks a PDF, JPG or PNG and uploads it straight away; the step attaches it when it's saved.
 * A saved file can be downloaded. Needs a MerchantFilesProvider around it.
 */
export function FileField({
  label,
  kind,
  value,
  onChange,
  error,
  disabled = false,
}: {
  label: string
  kind: DocumentKind
  value: DocumentValue | null
  onChange: (value: DocumentValue | null) => void
  error?: string
  disabled?: boolean
}) {
  const id = useId()
  const files = useContext(MerchantFilesContext)
  const [uploading, setUploading] = useState<string | null>(null)
  const [problem, setProblem] = useState<string | null>(null)
  const [downloading, setDownloading] = useState(false)

  const pick = async (file: File | undefined) => {
    if (!file || !files) return
    const wrong = documentProblem(file)
    if (wrong) {
      setProblem(wrong)
      return
    }
    setProblem(null)
    setUploading(file.name)
    const end = files.begin()
    try {
      onChange(await uploadDocument(files.merchantId, kind, file))
    } catch (e) {
      const failure = formErrorsFrom(e)
      setProblem(
        failure.fields.file ?? failure.fields.kind ?? failure.root ?? "Couldn't upload the file",
      )
    } finally {
      setUploading(null)
      end()
    }
  }

  const download = async () => {
    if (!files || !value?.path) return
    setDownloading(true)
    try {
      await downloadDocument(files.merchantId, value.path, value.fileName)
    } catch (e) {
      setProblem(formErrorsFrom(e).root ?? "Couldn't download the file")
    } finally {
      setDownloading(false)
    }
  }

  // A document saved before files were stored: it has to be chosen again
  const missingFile = !!value && !value.uploadId && value.stored === false
  const canDownload = !!value && !value.uploadId && value.stored === true && !!value.path
  const message = problem ?? error

  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      <div
        className={cn(
          'flex items-center gap-3 rounded-md border border-dashed px-3 py-2.5',
          message || missingFile ? 'border-danger' : 'border-border',
        )}
      >
        {uploading ? (
          <LoaderCircle className="size-5 shrink-0 animate-spin text-primary" aria-hidden />
        ) : value && !missingFile ? (
          <FileText className="size-5 shrink-0 text-primary" aria-hidden />
        ) : missingFile ? (
          <CircleAlert className="size-5 shrink-0 text-danger" aria-hidden />
        ) : (
          <Paperclip className="size-5 shrink-0 text-muted" aria-hidden />
        )}
        <span className="min-w-0 flex-1 text-sm" aria-live="polite">
          {uploading ? (
            <>
              <span className="block truncate font-medium" title={uploading}>
                {uploading}
              </span>
              <span className="block text-xs text-muted">Uploading…</span>
            </>
          ) : value ? (
            <>
              <span className="block truncate font-medium" title={value.fileName}>
                {value.fileName}
              </span>
              <span className={cn('block text-xs', missingFile ? 'text-danger' : 'text-muted')}>
                {missingFile
                  ? 'The file wasn’t kept. Choose it again.'
                  : value.uploadId
                    ? `${formatSize(value.sizeBytes)}, uploaded. Saved with this step.`
                    : formatSize(value.sizeBytes)}
              </span>
            </>
          ) : (
            <span className="text-muted">PDF, JPG or PNG, up to 5 MB</span>
          )}
        </span>
        {canDownload && (
          <Button
            variant="ghost"
            size="sm"
            loading={downloading}
            onClick={() => void download()}
            aria-label={`Download ${value.fileName}`}
          >
            <Download /> Download
          </Button>
        )}
        <label
          htmlFor={id}
          className={cn(
            'inline-flex h-8 shrink-0 items-center rounded-md border border-border px-3 text-sm font-medium',
            disabled || uploading
              ? 'cursor-not-allowed opacity-60'
              : 'cursor-pointer hover:bg-accent',
          )}
        >
          {value ? 'Change' : 'Choose file'}
        </label>
        <input
          id={id}
          type="file"
          accept={DOCUMENT_ACCEPT}
          disabled={disabled || !!uploading}
          aria-invalid={!!message || missingFile}
          className="sr-only"
          onChange={(e) => {
            void pick(e.target.files?.[0])
            e.target.value = ''
          }}
        />
      </div>
      {message ? (
        <p className="text-xs font-medium text-danger">{message}</p>
      ) : (
        <p className="text-xs text-muted">PDF, JPG or PNG, up to 5 MB. Kept private.</p>
      )}
    </div>
  )
}
