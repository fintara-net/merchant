/**
 * Copies text to the clipboard. Browsers only offer the clipboard API on HTTPS (and localhost),
 * so on a plain-http server this falls back to the older copy command.
 * Returns false when neither works; callers keep the text on screen to copy by hand.
 */
export async function copyText(text: string): Promise<boolean> {
  if (window.isSecureContext && navigator.clipboard) {
    try {
      await navigator.clipboard.writeText(text)
      return true
    } catch {
      // Blocked by the browser: try the fallback
    }
  }

  const area = document.createElement('textarea')
  area.value = text
  area.setAttribute('readonly', '')
  // Kept off screen so the page doesn't jump while it's selected
  area.style.position = 'fixed'
  area.style.top = '-1000px'
  const previous = document.activeElement as HTMLElement | null
  document.body.append(area)
  area.select()
  try {
    // Deprecated, but the only way to copy without HTTPS
    return document.execCommand('copy')
  } catch {
    return false
  } finally {
    area.remove()
    previous?.focus()
  }
}
