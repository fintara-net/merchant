/**
 * Names shown instead of the gateway's test bank names, by bank code. Display only: the id and
 * code sent to the server don't change. Remove an entry to show the gateway's own name again.
 */
const DISPLAY_NAMES: Record<string, { name: string; shortName: string }> = {
  MOCK_BANK_A: { name: 'Fintara Bank Limited', shortName: 'FB' },
  MOCK_BANK_B: { name: 'Digiverse Bank Limited', shortName: 'DB' },
}

/** The bank as the screens show it */
export function withDisplayName<T extends { code: string; name: string; shortName?: string }>(
  bank: T,
): T {
  const shown = DISPLAY_NAMES[bank.code.trim().toUpperCase()]
  if (!shown) return bank
  return {
    ...bank,
    name: shown.name,
    ...(bank.shortName === undefined ? {} : { shortName: shown.shortName }),
  }
}
