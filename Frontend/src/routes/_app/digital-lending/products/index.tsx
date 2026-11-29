import { createFileRoute } from '@tanstack/react-router'
import { Package } from 'lucide-react'
import { Page } from '@/components/layout/page'
import { EmptyState } from '@/components/ui/table'

export const Route = createFileRoute('/_app/digital-lending/products/')({
  component: ProductsPage,
})

/** The products a store can sell on EMI. A placeholder until the product list is built. */
function ProductsPage() {
  return (
    <Page title="Products">
      <EmptyState
        icon={<Package />}
        title="No Products Yet"
        description="The products you sell on EMI will show here."
      />
    </Page>
  )
}
