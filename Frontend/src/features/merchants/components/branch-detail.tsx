import { Link } from '@tanstack/react-router'
import { ArrowLeft, ArrowLeftRight, Landmark, Store } from 'lucide-react'
import type { ReactNode } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import type { MerchantOnboarding } from '../onboarding'

/** A link that looks like an outline button */
const linkButton =
  'inline-flex h-9 items-center gap-2 rounded-md border border-border bg-surface px-4 text-sm font-medium hover:bg-accent'

type Account = MerchantOnboarding['settlement']['outletAccounts'][number]

/** One branch of a merchant: its contact, outlets, terminals and where each outlet is paid */
export function BranchDetail({
  merchant,
  branchId,
  onBack,
}: {
  merchant: MerchantOnboarding
  branchId: string
  onBack: () => void
}) {
  const merchantId = merchant.id
  const branch = merchant.branches.find((b) => b.id === branchId)
  const backToMerchants = onBack

  const back = (
    <Button variant="outline" onClick={backToMerchants}>
      <ArrowLeft /> Merchants
    </Button>
  )

  if (!branch) {
    return (
      <Page title="Branch not found" actions={back}>
        <EmptyState
          icon={<Store />}
          title="This branch isn't part of the merchant any more"
          description="It may have been removed in onboarding. Open the merchant's branches from the Merchants page."
          action={back}
        />
      </Page>
    )
  }

  const terminals = branch.outlets.reduce((sum, o) => sum + o.terminals.length, 0)
  const accounts = new Map(merchant.settlement.outletAccounts.map((a) => [a.outletId, a]))
  const company = merchant.settlement.company

  return (
    <Page
      title={branch.name}
      figures={[
        { label: 'Outlets', value: branch.outlets.length },
        { label: 'Terminals', value: terminals },
      ]}
      actions={
        <>
          <Link
            to="/transactions"
            search={{ merchant: merchantId, branch: branch.id }}
            className={linkButton}
          >
            <ArrowLeftRight className="size-4" aria-hidden /> Transactions
          </Link>
          <Link
            to="/settlements"
            search={{ merchant: merchantId, branch: branch.id }}
            className={linkButton}
          >
            <Landmark className="size-4" aria-hidden /> Settlements
          </Link>
          {back}
        </>
      }
      flush
    >
      <dl className="grid gap-x-8 gap-y-3 border-b border-rule px-4 py-4 text-sm sm:grid-cols-3 sm:px-6">
        <Detail label="Merchant">
          {merchant.company.name}
          <span className="block text-xs text-muted">{merchant.company.merchantCode}</span>
        </Detail>
        <Detail label="Branch contact">{branch.contactNumber}</Detail>
        <Detail label="Company account">
          {company ? (
            <AccountText account={company} />
          ) : (
            <span className="text-muted">Not added yet</span>
          )}
        </Detail>
      </dl>

      {branch.outlets.length === 0 ? (
        <EmptyState
          icon={<Store />}
          title="No outlets in this branch"
          description="Outlets are added in the merchant's onboarding."
        />
      ) : (
        <>
          {/* Tablet & desktop */}
          <div className="hidden md:block">
            <Table>
              <THead>
                <tr>
                  <Th>Outlet</Th>
                  <Th>Contact</Th>
                  <Th>Terminals</Th>
                  <Th>Settlement account</Th>
                  <Th>
                    <span className="sr-only">Transactions</span>
                  </Th>
                </tr>
              </THead>
              <TBody>
                {branch.outlets.map((outlet) => {
                  const account = accounts.get(outlet.id)
                  return (
                    <tr key={outlet.id}>
                      <Td className="font-medium">{outlet.name}</Td>
                      <Td>{outlet.contactNumber}</Td>
                      <Td>
                        <Terminals ids={outlet.terminals} />
                      </Td>
                      <Td>
                        {account ? (
                          <AccountText account={account} />
                        ) : (
                          <span className="text-muted">Company account</span>
                        )}
                      </Td>
                      <Td className="text-right">
                        <Link
                          to="/transactions"
                          search={{ merchant: merchantId, outlet: outlet.id }}
                          className="font-medium text-primary underline-offset-4 hover:underline"
                        >
                          Transactions
                        </Link>
                      </Td>
                    </tr>
                  )
                })}
              </TBody>
            </Table>
          </div>

          {/* Phone */}
          <ul className="divide-y divide-rule md:hidden">
            {branch.outlets.map((outlet) => {
              const account = accounts.get(outlet.id)
              return (
                <li key={outlet.id} className="flex flex-col gap-1 px-4 py-3 text-sm">
                  <p className="font-medium">{outlet.name}</p>
                  <p className="text-xs text-muted">{outlet.contactNumber}</p>
                  <Terminals ids={outlet.terminals} />
                  <p className="text-xs text-muted">
                    Paid into:{' '}
                    {account ? `${account.bankName}, ${account.accountNumber}` : 'company account'}
                  </p>
                  <Link
                    to="/transactions"
                    search={{ merchant: merchantId, outlet: outlet.id }}
                    className="text-xs font-medium text-primary underline-offset-4 hover:underline"
                  >
                    View transactions
                  </Link>
                </li>
              )
            })}
          </ul>
        </>
      )}

      <div className="border-t border-rule px-4 py-3 text-sm sm:px-6">
        <Link
          to="/merchants/onboarding"
          search={{ id: merchantId, step: 'outlets' }}
          className="font-medium text-primary underline-offset-4 hover:underline"
        >
          {merchant.status === 'active'
            ? 'View in onboarding'
            : 'Change branches and outlets in onboarding'}
        </Link>
      </div>
    </Page>
  )
}

function Detail({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-xs text-muted">{label}</dt>
      <dd className="mt-0.5 break-words">{children}</dd>
    </div>
  )
}

function Terminals({ ids }: { ids: string[] }) {
  return ids.length === 0 ? (
    <span className="text-xs text-muted">No terminals</span>
  ) : (
    <span className="flex flex-wrap gap-1">
      {ids.map((tid) => (
        <span key={tid} className="rounded bg-accent px-1.5 py-0.5 text-xs tracking-wide">
          {tid}
        </span>
      ))}
    </span>
  )
}

function AccountText({ account }: { account: Account }) {
  return (
    <>
      {account.bankName}, {account.bankBranch}
      <span className="block text-xs text-muted">
        {account.accountName}, {account.accountNumber}
      </span>
    </>
  )
}
