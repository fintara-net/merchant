import { Check } from 'lucide-react'
import { DeviceLockTag } from '@/features/products'
import { cn } from '@/lib/utils'
import { rs } from '../format'
import type { Product } from '../types'

type PanelProduct = Pick<Product, 'name' | 'mrpPaisa'> &
  Partial<
    Pick<Product, 'brand' | 'categoryName' | 'imageUrl' | 'model' | 'specs' | 'deviceLockEnabled'>
  >

/** The chosen product as the side panel shows it: photo, brand, name, MRP and key specs */
export function ProductPanel({
  product,
  compact = false,
  className,
}: {
  product: PanelProduct
  /** A shorter photo and tighter text, for pages that should fit one screen */
  compact?: boolean
  className?: string
}) {
  const kind = [product.brand, product.categoryName].filter(Boolean).join(' · ')
  return (
    <aside
      aria-label="Product"
      className={cn('overflow-hidden rounded-lg border border-border bg-surface', className)}
    >
      {product.imageUrl && (
        <img
          src={product.imageUrl}
          alt={product.name}
          className={cn(
            'w-full border-b border-border bg-white object-contain',
            compact ? 'h-36 p-3' : 'aspect-[4/3] p-4',
          )}
        />
      )}
      <div className={compact ? 'px-4 pt-3 pb-4' : 'px-5 pt-4 pb-5'}>
        {kind && <p className="text-xs text-muted">{kind}</p>}
        <h2 className="mt-1 text-lg font-semibold text-balance">{product.name}</h2>
        {product.deviceLockEnabled && (
          <p className="mt-1.5">
            <DeviceLockTag />
          </p>
        )}
        {product.model && <p className="text-xs text-muted">Model {product.model}</p>}
        <p className="mt-2.5 text-xl font-bold text-primary tabular-nums">
          <span className="text-xs font-normal text-muted">MRP</span> {rs(product.mrpPaisa)}
        </p>
        {product.specs && product.specs.length > 0 && (
          <>
            <h3 className={cn('text-sm font-semibold text-muted', compact ? 'mt-3' : 'mt-4')}>
              Specifications
            </h3>
            <ul className={cn('mt-2 flex flex-col text-sm', compact ? 'gap-1' : 'gap-2')}>
              {product.specs.map((spec) => (
                <li key={spec} className="flex items-start gap-2">
                  <Check aria-hidden className="mt-0.5 size-4 shrink-0 text-success" />
                  {spec}
                </li>
              ))}
            </ul>
          </>
        )}
      </div>
    </aside>
  )
}
