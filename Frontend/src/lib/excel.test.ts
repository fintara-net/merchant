import { describe, expect, it } from 'vitest'
import { columnName, crc32, escapeXml, excelBytes, type ExcelColumn } from './excel'

/** Reads a stored (uncompressed) zip back: each file's name and text, checking its CRC-32 */
function unzip(bytes: Uint8Array) {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength)
  const end = bytes.length - 22
  expect(view.getUint32(end, true)).toBe(0x06054b50)
  const count = view.getUint16(end + 10, true)
  let at = view.getUint32(end + 16, true)
  const files = new Map<string, string>()
  const dec = new TextDecoder()
  for (let i = 0; i < count; i++) {
    expect(view.getUint32(at, true)).toBe(0x02014b50)
    const crc = view.getUint32(at + 16, true)
    const size = view.getUint32(at + 24, true)
    const nameLength = view.getUint16(at + 28, true)
    const local = view.getUint32(at + 42, true)
    const name = dec.decode(bytes.subarray(at + 46, at + 46 + nameLength))
    expect(view.getUint32(local, true)).toBe(0x04034b50)
    const start = local + 30 + view.getUint16(local + 26, true)
    const data = bytes.subarray(start, start + size)
    expect(crc32(data)).toBe(crc)
    files.set(name, dec.decode(data))
    at += 46 + nameLength
  }
  return files
}

interface Row {
  name: string
  amount: number | null
}

const COLUMNS: ExcelColumn<Row>[] = [
  { header: 'Customer', value: (r) => r.name, width: 24 },
  { header: 'Amount (NPR)', value: (r) => r.amount, money: true },
]

describe('excel', () => {
  it('works out CRC-32 the standard way', () => {
    expect(crc32(new TextEncoder().encode('123456789'))).toBe(0xcbf43926)
  })

  it('names columns like Excel', () => {
    expect([0, 25, 26, 27, 701, 702].map(columnName)).toEqual(['A', 'Z', 'AA', 'AB', 'ZZ', 'AAA'])
  })

  it('escapes text for XML', () => {
    expect(escapeXml('Tom & "Jerry" <TV>\u0001')).toBe('Tom &amp; &quot;Jerry&quot; &lt;TV&gt;')
  })

  it('makes a zip with the parts Excel needs', () => {
    const files = unzip(excelBytes('Loans', COLUMNS, []))
    expect([...files.keys()]).toEqual([
      '[Content_Types].xml',
      '_rels/.rels',
      'xl/workbook.xml',
      'xl/_rels/workbook.xml.rels',
      'xl/styles.xml',
      'xl/worksheets/sheet1.xml',
    ])
    expect(files.get('xl/workbook.xml')).toContain('<sheet name="Loans"')
  })

  it('writes a bold header, text and money as numbers', () => {
    const rows: Row[] = [
      { name: 'Ram & Sita', amount: 149999 },
      { name: 'Hari', amount: null },
    ]
    const sheet = unzip(excelBytes('Loans', COLUMNS, rows)).get('xl/worksheets/sheet1.xml') ?? ''
    expect(sheet).toContain('<c r="A1" t="inlineStr" s="1"><is><t xml:space="preserve">Customer')
    expect(sheet).toContain('<t xml:space="preserve">Ram &amp; Sita</t>')
    expect(sheet).toContain('<c r="B2" s="2"><v>149999</v></c>')
    // An empty value leaves the cell out
    expect(sheet).not.toContain('r="B3"')
    expect(sheet).toContain('<col min="1" max="1" width="24" customWidth="1"/>')
    expect(sheet).toContain('<autoFilter ref="A1:B3"/>')
  })

  it('keeps a sheet name Excel accepts', () => {
    const workbook = unzip(excelBytes('Loans: 1/12 [all] and a very long name', COLUMNS, [])).get(
      'xl/workbook.xml',
    )
    expect(workbook).toContain('<sheet name="Loans  1 12  all  and a very lo"')
  })
})
