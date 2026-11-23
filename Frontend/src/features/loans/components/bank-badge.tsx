import { cn } from '@/lib/utils'
import { bankInitials, bankLogo } from '../bank-logos'

/** The bank's logo in a small white box (its initials when there's no logo yet) */
export function BankBadge({
  bank,
  className,
}: {
  bank: { code: string; name: string }
  className?: string
}) {
  const logo = bankLogo(bank.code)
  return (
    <span
      className={cn(
        'grid h-[34px] w-[76px] shrink-0 place-items-center overflow-hidden rounded-lg bg-white px-1.5 py-1',
        className,
      )}
    >
      {logo ? (
        <img src={logo} alt="" className="block max-h-full max-w-full object-contain" />
      ) : (
        <span aria-hidden className="text-[11px] font-extrabold text-primary">
          {bankInitials(bank.name)}
        </span>
      )}
    </span>
  )
}
