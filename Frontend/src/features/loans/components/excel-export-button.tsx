import { FileSpreadsheet } from 'lucide-react'
import { useState } from 'react'
import { Button } from '@/components/ui/button'
import { toast } from '@/components/ui/toast'

/**
 * "Export to Excel": downloads every row that matches the filters. `onExport` makes and saves the
 * file and says how many rows it holds.
 */
export function ExcelExportButton({
  onExport,
  empty,
  className,
}: {
  onExport: () => Promise<number>
  /** Nothing matches the filters */
  empty: boolean
  className?: string
}) {
  const [exporting, setExporting] = useState(false)

  const run = async () => {
    setExporting(true)
    try {
      const count = await onExport()
      toast.success(`Exported ${count} ${count === 1 ? 'row' : 'rows'} to Excel`)
    } catch {
      toast.error("The export couldn't be made. Try again.")
    } finally {
      setExporting(false)
    }
  }

  return (
    <Button
      loading={exporting}
      disabled={empty}
      title={empty ? 'Nothing to export for these filters' : 'Download as Excel'}
      onClick={() => void run()}
      className={className}
    >
      <FileSpreadsheet aria-hidden />
      Export to Excel
    </Button>
  )
}
