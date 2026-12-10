import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '@/lib/api-client'
import type { DocumentValue } from '../onboarding'
import { FileField, MerchantFilesProvider, StepFooter } from './onboarding-ui'

const mocks = vi.hoisted(() => ({ upload: vi.fn(), download: vi.fn() }))
vi.mock('../api', () => ({ uploadDocument: mocks.upload, downloadDocument: mocks.download }))

const pdf = (name = 'reg.pdf', size = 2048) =>
  new File([new Uint8Array(size)], name, { type: 'application/pdf' })

/** A file field in a step with a Save button, keeping its value like the step's form does */
function Harness({
  initial = null,
  onValue = () => {},
}: {
  initial?: DocumentValue | null
  onValue?: (v: DocumentValue | null) => void
}) {
  const [value, setValue] = useState<DocumentValue | null>(initial)
  return (
    <MerchantFilesProvider merchantId="m1">
      <form onSubmit={(e) => e.preventDefault()}>
        <FileField
          label="Company registration certificate"
          kind="registration"
          value={value}
          onChange={(v) => {
            setValue(v)
            onValue(v)
          }}
        />
        <StepFooter />
      </form>
    </MerchantFilesProvider>
  )
}

const input = () => screen.getByLabelText('Company registration certificate')

beforeEach(() => {
  mocks.upload.mockReset()
  mocks.download.mockReset()
})

describe('FileField', () => {
  it('uploads a picked file straight away and keeps its upload id for the save', async () => {
    const uploaded = {
      fileName: 'reg.pdf',
      contentType: 'application/pdf',
      sizeBytes: 2048,
      uploadId: 'u1',
    }
    mocks.upload.mockResolvedValue(uploaded)
    const onValue = vi.fn()
    render(<Harness onValue={onValue} />)

    const file = pdf()
    await userEvent.upload(input(), file)

    expect(mocks.upload).toHaveBeenCalledWith('m1', 'registration', file)
    expect(await screen.findByText(/uploaded\. Saved with this step\./)).toBeInTheDocument()
    expect(onValue).toHaveBeenLastCalledWith(uploaded)
  })

  it('holds the step’s Save until the upload finishes', async () => {
    let finish: (v: DocumentValue) => void = () => {}
    mocks.upload.mockReturnValue(new Promise<DocumentValue>((resolve) => (finish = resolve)))
    render(<Harness />)

    await userEvent.upload(input(), pdf())

    const save = screen.getByRole('button', { name: 'Uploading files…' })
    expect(save).toBeDisabled()
    expect(screen.getByText('Uploading…')).toBeInTheDocument()

    finish({ fileName: 'reg.pdf', contentType: 'application/pdf', sizeBytes: 2048, uploadId: 'u1' })
    expect(await screen.findByRole('button', { name: 'Save and continue' })).toBeEnabled()
  })

  it('refuses a wrong type or an oversized file without uploading it', async () => {
    render(<Harness />)

    // The input's accept list would hide it in a browser; the check still stands
    await userEvent.upload(
      input(),
      new File(['x'], 'tool.exe', { type: 'application/x-msdownload' }),
      {
        applyAccept: false,
      },
    )
    expect(screen.getByText('Use a PDF, JPG or PNG file')).toBeInTheDocument()

    await userEvent.upload(input(), pdf('big.pdf', 5 * 1024 * 1024 + 1))
    expect(screen.getByText('The file must be 5 MB or smaller')).toBeInTheDocument()
    expect(mocks.upload).not.toHaveBeenCalled()
  })

  it('shows why the server refused the file', async () => {
    mocks.upload.mockRejectedValue(
      new ApiError(400, 'Some fields are not valid.', {
        errors: { file: 'Use a PDF, JPG or PNG file.' },
      }),
    )
    const onValue = vi.fn()
    render(<Harness onValue={onValue} />)

    await userEvent.upload(input(), pdf('renamed.pdf'))

    expect(await screen.findByText('Use a PDF, JPG or PNG file.')).toBeInTheDocument()
    expect(onValue).not.toHaveBeenCalled()
    expect(screen.getByRole('button', { name: 'Save and continue' })).toBeEnabled()
  })

  it('downloads a stored file', async () => {
    mocks.download.mockResolvedValue(undefined)
    render(
      <Harness
        initial={{
          fileName: 'reg.pdf',
          contentType: 'application/pdf',
          sizeBytes: 2048,
          stored: true,
          path: 'registration',
        }}
      />,
    )

    await userEvent.click(screen.getByRole('button', { name: 'Download reg.pdf' }))

    await waitFor(() =>
      expect(mocks.download).toHaveBeenCalledWith('m1', 'registration', 'reg.pdf'),
    )
  })

  it('asks again for a document saved before files were stored', () => {
    render(
      <Harness
        initial={{
          fileName: 'old.pdf',
          contentType: 'application/pdf',
          sizeBytes: 10,
          stored: false,
        }}
      />,
    )

    expect(screen.getByText('The file wasn’t kept. Choose it again.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Download/ })).not.toBeInTheDocument()
  })
})
