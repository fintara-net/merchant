/** Hands a downloaded file to the browser to save, e.g. an Excel export */
export function saveFile(blob: Blob, fileName: string) {
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  document.body.append(link)
  link.click()
  link.remove()
  // Give the browser a moment to start the download before the link is released
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}
