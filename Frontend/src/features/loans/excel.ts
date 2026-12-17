import { toExcel, type ExcelColumn } from '@/lib/excel'
import { saveFile } from '@/lib/save-file'
import { formatTransactionDate } from '@/features/transactions'
import { loansApi, type ApplicationSearch, type LoanSettlementSearch } from './api'
import { LOAN_STATUS_LABELS, PAYMENT_METHOD_LABELS, SETTLEMENT_STATE_LABELS } from './labels'
import type { ApplicationListItem, LoanSettlement } from './types'

/**
 * The Excel exports on Reports and Settlements: every row that matches the filters, not just the
 * page on screen. Made in the browser for now; later these can become backend downloads, like
 * the transactions export.
 */

/** Pages through a list (the LOS returns at most 100 rows a call) */
async function everyRow<T>(
  fetchPage: (page: number) => Promise<{ items: T[]; total: number }>,
): Promise<T[]> {
  const rows: T[] = []
  for (let page = 1; ; page++) {
    const list = await fetchPage(page)
    rows.push(...list.items)
    if (rows.length >= list.total || list.items.length === 0) return rows
  }
}

const rupees = (paisa: number | null | undefined) => (paisa == null ? null : paisa / 100)
const dateTime = (iso: string | null | undefined) => (iso ? formatTransactionDate(iso) : null)

/** Today in Nepal Time, for the file name */
const nepalToday = () => new Date(Date.now() + (5 * 60 + 45) * 60_000).toISOString().slice(0, 10)

const APPLICATION_COLUMNS: ExcelColumn<ApplicationListItem>[] = [
  { header: 'Application No.', value: (a) => a.reference, width: 18 },
  { header: 'Started', value: (a) => dateTime(a.createdAt), width: 22 },
  { header: 'Mode', value: (a) => PAYMENT_METHOD_LABELS[a.paymentMethod ?? 'LOAN'], width: 10 },
  {
    header: 'Reference No.',
    // The number for the stage reached; a draft has none yet
    value: (a) => (a.ref.label === 'Application No.' ? null : a.ref.value),
    width: 18,
  },
  { header: 'Customer', value: (a) => a.accountName, width: 26 },
  { header: 'Mobile', value: (a) => a.mobileMasked, width: 14 },
  { header: 'Product', value: (a) => a.productName, width: 32 },
  { header: 'Category', value: (a) => a.categoryName, width: 18 },
  { header: 'Brand', value: (a) => a.brand, width: 12 },
  { header: 'MRP (NPR)', value: (a) => rupees(a.mrpPaisa), money: true, width: 14 },
  { header: 'Bank', value: (a) => a.bank.name, width: 26 },
  { header: 'EMI Loan Amount (NPR)', value: (a) => rupees(a.loanPaisa), money: true, width: 22 },
  { header: 'Number of EMIs', value: (a) => a.tenure, width: 15 },
  {
    header: 'Monthly Installment (NPR)',
    value: (a) => rupees(a.emiPaisa),
    money: true,
    width: 24,
  },
  { header: 'Status', value: (a) => LOAN_STATUS_LABELS[a.status], width: 14 },
  { header: 'Stage', value: (a) => a.stageLabel, width: 34 },
  { header: 'Sold Without IMEI', value: (a) => (a.soldWithoutImei ? 'Yes' : ''), width: 18 },
  { header: 'DOI No.', value: (a) => a.deliveryInvoiceNo, width: 14 },
]

const SETTLEMENT_COLUMNS: ExcelColumn<LoanSettlement>[] = [
  { header: 'DOI No.', value: (s) => s.deliveryInvoiceNo, width: 14 },
  { header: 'Booked', value: (s) => dateTime(s.approvedAt), width: 22 },
  { header: 'Application No.', value: (s) => s.reference, width: 18 },
  { header: 'Mode', value: (s) => PAYMENT_METHOD_LABELS[s.paymentMethod ?? 'LOAN'], width: 10 },
  { header: 'Customer', value: (s) => s.accountName, width: 26 },
  { header: 'Product', value: (s) => s.productName, width: 32 },
  { header: 'Sold Without IMEI', value: (s) => (s.soldWithoutImei ? 'Yes' : ''), width: 18 },
  { header: 'Bank', value: (s) => s.bank.name, width: 26 },
  { header: 'Loan Account No.', value: (s) => s.loanAccountNo, width: 18 },
  { header: 'EMI Loan Amount (NPR)', value: (s) => rupees(s.loanPaisa), money: true, width: 22 },
  {
    header: 'Paid by QR (NPR)',
    value: (s) => rupees(s.qrPaisa),
    money: true,
    width: 24,
  },
  {
    header: 'Service Fee (NPR)',
    value: (s) => rupees(s.serviceFeePaisa),
    money: true,
    width: 18,
  },
  { header: 'VAT (NPR)', value: (s) => rupees(s.vatPaisa), money: true, width: 14 },
  {
    header: 'Settlement Amount (NPR)',
    value: (s) => rupees(s.settlementPaisa),
    money: true,
    width: 24,
  },
  { header: 'Status', value: (s) => SETTLEMENT_STATE_LABELS[s.settlementState], width: 12 },
  { header: 'Settled On', value: (s) => dateTime(s.settledAt), width: 22 },
]

/** Every application matching Reports' search and filters, saved as an Excel file */
export async function downloadApplicationsExcel(search: ApplicationSearch) {
  const rows = await everyRow((page) =>
    loansApi.listApplications({ ...search, page, pageSize: 100 }),
  )
  const period =
    search.from || search.to
      ? `${search.from ?? 'start'}-to-${search.to ?? nepalToday()}`
      : nepalToday()
  saveFile(
    toExcel('Loan Applications', APPLICATION_COLUMNS, rows),
    `loan-applications-${period}.xlsx`,
  )
  return rows.length
}

/** Every approved loan matching the Settlements period and filters, saved as an Excel file */
export async function downloadSettlementsExcel(search: LoanSettlementSearch) {
  const rows = await everyRow((page) =>
    loansApi.listSettlements({ ...search, page, pageSize: 100 }),
  )
  saveFile(
    toExcel('Loan Settlements', SETTLEMENT_COLUMNS, rows),
    `loan-settlements-${nepalToday()}.xlsx`,
  )
  return rows.length
}
