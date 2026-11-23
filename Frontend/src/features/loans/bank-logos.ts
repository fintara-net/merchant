/**
 * Bank logos, one file per bank in src/assets/banks named by the bank code LOS sends, e.g.
 * SIDDNPKA.jpg. Dropping in a new file is enough: no code change.
 */
const files = import.meta.glob<string>('/src/assets/banks/*.{png,jpg,jpeg,webp,svg}', {
  eager: true,
  import: 'default',
})

const LOGOS: Record<string, string> = Object.fromEntries(
  Object.entries(files).map(([path, url]) => [
    (path.split('/').pop() ?? '').replace(/\.[^.]+$/, '').toUpperCase(),
    url,
  ]),
)

/** The bank's logo, or null when there's no file for its code */
export function bankLogo(code: string | null | undefined) {
  return code ? (LOGOS[code.trim().toUpperCase()] ?? null) : null
}

/** "Global IME Bank Ltd" → "GIB": shown when a bank has no logo yet */
export function bankInitials(name: string) {
  return name
    .split(/\s+/)
    .filter((w) => /^[A-Za-z]/.test(w) && !/^(ltd|limited)\.?$/i.test(w))
    .map((w) => w[0])
    .join('')
    .slice(0, 3)
    .toUpperCase()
}
