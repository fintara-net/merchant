import { useId, useState } from 'react'
import { Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { formatMoney } from '@/features/transactions'
import { cn } from '@/lib/utils'
import type { Overview } from '../api'
import { axisRupees, bucketLabel, niceMax } from '../chart-scale'

type Point = Overview['series'][number]

/** The span a bucket covers, for the tooltip and table */
function bucketRange(start: string, bucket: Overview['bucket']) {
  if (bucket === 'day') return bucketLabel(start, 'day')
  const hour = Number(start.slice(11, 13))
  const next = `${String((hour + 1) % 24).padStart(2, '0')}:00`
  return `${bucketLabel(start, 'day')}, ${start.slice(11, 16)}–${next}`
}

/**
 * Successful sales over the period, one column per hour or day. One series, so no legend:
 * the heading names it. Every column shows its value on hover and keyboard focus, and the
 * table view lists them all.
 */
export function SalesChart({ series, bucket }: { series: Point[]; bucket: Overview['bucket'] }) {
  const [active, setActive] = useState<number | null>(null)
  const [asTable, setAsTable] = useState(false)
  const tableId = useId()

  const top = niceMax(Math.max(...series.map((p) => p.amount / 100), 0))
  const ticks = [0, 0.25, 0.5, 0.75, 1].map((f) => top * f)
  // Label every bucket when they fit, otherwise every few
  const labelEvery = bucket === 'hour' ? 3 : series.length > 10 ? Math.ceil(series.length / 8) : 1
  const point = active === null ? null : series[active]

  return (
    <div className="flex flex-col gap-3">
      <div className="flex justify-end">
        <button
          type="button"
          aria-expanded={asTable}
          aria-controls={tableId}
          onClick={() => setAsTable((v) => !v)}
          className="text-sm font-medium text-primary underline-offset-4 hover:underline"
        >
          {asTable ? 'Show as chart' : 'Show as table'}
        </button>
      </div>

      {asTable ? (
        <div id={tableId} className="max-h-80 overflow-y-auto rounded-md border border-border">
          <Table>
            <THead>
              <tr>
                <Th>{bucket === 'hour' ? 'Hour' : 'Day'}</Th>
                <Th className="text-right">Sales</Th>
                <Th className="text-right">Amount (NPR)</Th>
              </tr>
            </THead>
            <TBody>
              {series.map((p) => (
                <tr key={p.start}>
                  <Td>{bucketRange(p.start, bucket)}</Td>
                  <Td className="text-right">{p.count}</Td>
                  <Td className="text-right">{formatMoney(p.amount)}</Td>
                </tr>
              ))}
            </TBody>
          </Table>
        </div>
      ) : (
        <div className="flex gap-3">
          {/* Y axis */}
          <div className="relative h-56 w-12 shrink-0 text-right text-xs text-muted" aria-hidden>
            {ticks.map((t) => (
              <span
                key={t}
                className="absolute right-0 -translate-y-1/2 tabular-nums"
                style={{ bottom: `${(t / top) * 100}%` }}
              >
                {axisRupees(t)}
              </span>
            ))}
          </div>

          <div className="min-w-0 flex-1">
            <div className="relative h-56" onPointerLeave={() => setActive(null)}>
              {/* Recessive gridlines: hairline, solid */}
              {ticks.map((t) => (
                <div
                  key={t}
                  aria-hidden
                  className={cn('absolute inset-x-0 h-px', t === 0 ? 'bg-border' : 'bg-rule')}
                  style={{ bottom: `${(t / top) * 100}%` }}
                />
              ))}

              {/* Columns: thin, 4px rounded data-end, square at the baseline */}
              <div className="absolute inset-0 flex items-end gap-0.5">
                {series.map((p, i) => (
                  <button
                    key={p.start}
                    type="button"
                    aria-label={`${bucketRange(p.start, bucket)}: ${p.count} successful ${p.count === 1 ? 'sale' : 'sales'}, NPR ${formatMoney(p.amount)}`}
                    onPointerEnter={() => setActive(i)}
                    onFocus={() => setActive(i)}
                    onBlur={() => setActive(null)}
                    // The whole slot is the hit target, not just the painted column
                    className="flex h-full min-w-0 flex-1 items-end justify-center outline-offset-2"
                  >
                    <span
                      className={cn(
                        'block w-full max-w-6 rounded-t bg-primary transition-opacity',
                        active !== null && active !== i && 'opacity-60',
                      )}
                      style={{
                        height: p.amount > 0 ? `max(2px, ${(p.amount / 100 / top) * 100}%)` : 0,
                      }}
                    />
                  </button>
                ))}
              </div>

              {point && active !== null && (
                <div
                  role="status"
                  className="pointer-events-none absolute -top-2 z-10 -translate-x-1/2 -translate-y-full rounded-md border border-border bg-surface px-3 py-2 text-xs whitespace-nowrap shadow-sm"
                  style={{
                    left: `${Math.min(Math.max(((active + 0.5) / series.length) * 100, 12), 88)}%`,
                  }}
                >
                  <p className="text-sm font-semibold tabular-nums">
                    NPR {formatMoney(point.amount)}
                  </p>
                  <p className="text-muted">
                    {point.count} {point.count === 1 ? 'sale' : 'sales'},{' '}
                    {bucketRange(point.start, bucket)}
                  </p>
                </div>
              )}
            </div>

            {/* X axis */}
            <div className="mt-2 flex gap-0.5 text-xs text-muted" aria-hidden>
              {series.map((p, i) => (
                <span key={p.start} className="min-w-0 flex-1 text-center whitespace-nowrap">
                  {i % labelEvery === 0 ? bucketLabel(p.start, bucket) : ''}
                </span>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
