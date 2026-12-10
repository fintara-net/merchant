import { describe, expect, it } from 'vitest'
import {
  businessFormSchema,
  companyFormSchema,
  documentProblem,
  contactsFormSchema,
  nepalToday,
  nextStep,
  onboardingSearchSchema,
  outletChoices,
  outletsDefaults,
  outletsFormSchema,
  parseTerminals,
  previousStep,
  sampleBusiness,
  sampleCompany,
  sampleContacts,
  sampleOutlets,
  sampleSettlement,
  sampleShareholders,
  settlementFormSchema,
  shareholdersDefaults,
  shareholdersFormSchema,
  shareTotal,
  yearsSince,
  type MerchantOnboarding,
} from './onboarding'
import { merchantSchema } from './schemas'

const valid = {
  name: ' Everest Mart Pvt Ltd ',
  merchantCode: 'mer-0002',
  panNumber: '987654321',
  registrationNumber: 'REG-2071/72',
  registrationDate: '2015-04-14',
  phoneNumber: '9801234567',
  email: 'Accounts@Everest.test',
}

describe('yearsSince', () => {
  it('counts whole years, only after the anniversary', () => {
    expect(yearsSince('2015-04-14', '2026-04-13')).toBe(10)
    expect(yearsSince('2015-04-14', '2026-04-14')).toBe(11)
    expect(yearsSince('2026-01-01', '2026-11-20')).toBe(0)
  })

  it('gives nothing for an incomplete or future date', () => {
    expect(yearsSince('', '2026-11-20')).toBeNull()
    expect(yearsSince('2027-01-01', '2026-11-20')).toBeNull()
  })
})

describe('nepalToday', () => {
  it('is already the next day in Nepal late in the UTC evening', () => {
    expect(nepalToday(new Date('2026-11-19T18:30:00Z'))).toBe('2026-11-20')
    expect(nepalToday(new Date('2026-11-19T18:00:00Z'))).toBe('2026-11-19')
  })
})

describe('companyFormSchema', () => {
  it('accepts valid details and tidies the code, name and email', () => {
    const result = companyFormSchema.parse(valid)
    expect(result.merchantCode).toBe('MER-0002')
    expect(result.name).toBe('Everest Mart Pvt Ltd')
    expect(result.email).toBe('accounts@everest.test')
  })

  it.each([
    ['registrationNumber', ''],
    ['registrationNumber', 'REG#1'],
    ['registrationDate', ''],
    ['registrationDate', '1899-12-31'],
    ['registrationDate', '2999-01-01'],
    ['panNumber', '12345'],
    ['merchantCode', 'M'],
  ])('rejects %s = %j', (field, value) => {
    expect(companyFormSchema.safeParse({ ...valid, [field]: value }).success).toBe(false)
  })
})

describe('merchant code', () => {
  const company = {
    name: 'Everest Mart',
    merchantCode: '',
    panNumber: '987654321',
    registrationNumber: 'REG-1',
    registrationDate: '2015-04-14',
    phoneNumber: '9801234567',
    email: 'a@everest.test',
  }

  it('allows up to 20 capitals, numbers or hyphens, in capitals', () => {
    expect(companyFormSchema.parse({ ...company, merchantCode: 'mer-0001' }).merchantCode).toBe(
      'MER-0001',
    )
    expect(companyFormSchema.safeParse({ ...company, merchantCode: 'A'.repeat(20) }).success).toBe(
      true,
    )
  })

  it('rejects codes that are too long, too short or have other symbols', () => {
    for (const merchantCode of ['A'.repeat(21), 'AB', 'MER_01', '-MER01', 'MER01-']) {
      expect(companyFormSchema.safeParse({ ...company, merchantCode }).success).toBe(false)
    }
  })
})

describe('onboarding search params', () => {
  it('drops an unknown step instead of failing', () => {
    expect(onboardingSearchSchema.parse({ id: 'abc', step: 'nonsense' })).toEqual({ id: 'abc' })
  })
})

describe('merchantSchema', () => {
  it('treats merchants from older servers as already onboarded', () => {
    const merchant = merchantSchema.parse({
      id: '1',
      name: 'Himal Traders',
      merchantCode: 'MER-001',
      panNumber: '123456789',
      phoneNumber: '9800000000',
      email: 'owner@himal.test',
      status: 'active',
    })
    expect(merchant.onboardingStatus).toBe('active')
  })
})

describe('step order', () => {
  it('moves forward and back through the steps', () => {
    expect(nextStep('company')).toBe('shareholders')
    expect(nextStep('settlement')).toBe('review')
    expect(nextStep('review')).toBe('review')
    expect(previousStep('company')).toBeNull()
    expect(previousStep('review')).toBe('settlement')
  })
})

describe('shareholders', () => {
  it('adds shares exactly, without floating-point drift', () => {
    expect(shareTotal(['33.33', '33.33', '33.34'])).toBe(100)
    expect(shareTotal(['60', '', 'abc'])).toBe(60)
  })

  it('requires shares to total 100% and both certificates', () => {
    const sample = {
      ...sampleShareholders(),
      registrationCertificate: storedDoc,
      panVatCertificate: uploadedDoc,
    }
    expect(shareholdersFormSchema.safeParse(sample).success).toBe(true)

    const short = {
      ...sample,
      shareholders: sample.shareholders.map((s) => ({ ...s, sharePercent: '30' })),
    }
    expect(shareholdersFormSchema.safeParse(short).success).toBe(false)
    expect(shareholdersFormSchema.safeParse({ ...sample, panVatCertificate: null }).success).toBe(
      false,
    )
  })

  it('needs each document uploaded or stored, not just its details', () => {
    const sample = { ...sampleShareholders(), panVatCertificate: storedDoc }
    // Saved before files were stored: only the details, so it must be uploaded again
    for (const registrationCertificate of [doc, { ...doc, stored: false }, null]) {
      expect(shareholdersFormSchema.safeParse({ ...sample, registrationCertificate }).success).toBe(
        false,
      )
    }
  })

  it('checks a picked file’s type and size before uploading it', () => {
    const file = (name: string, type: string, size: number) =>
      new File([new Uint8Array(size)], name, { type })
    expect(documentProblem(file('reg.pdf', 'application/pdf', 1000))).toBeNull()
    expect(documentProblem(file('scan.png', 'image/png', 1000))).toBeNull()
    expect(documentProblem(file('a.exe', 'application/x-msdownload', 100))).toBe(
      'Use a PDF, JPG or PNG file',
    )
    expect(documentProblem(file('empty.pdf', 'application/pdf', 0))).toBe('This file is empty')
    expect(documentProblem(file('big.pdf', 'application/pdf', 5 * 1024 * 1024 + 1))).toBe(
      'The file must be 5 MB or smaller',
    )
  })
})

describe('outlets', () => {
  it('reads terminal IDs separated by commas or spaces, in capitals', () => {
    expect(parseTerminals(' tid-01, TID-02  tid-03,,')).toEqual(['TID-01', 'TID-02', 'TID-03'])
  })

  it('catches a terminal entered twice', () => {
    const sample = sampleOutlets()
    const twice = {
      branches: sample.branches.map((b) => ({
        ...b,
        outlets: b.outlets.map((o) => ({ ...o, terminals: 'TID-SAME' })),
      })),
    }
    expect(outletsFormSchema.safeParse(twice).success).toBe(false)
  })
})

describe('settlement', () => {
  it('allows only one account per outlet', () => {
    const account = {
      outletId: 'o1',
      bankName: 'Nabil Bank',
      accountName: 'Shop',
      accountNumber: '0123456789',
      bankBranch: 'Kathmandu',
      cheque: storedDoc,
    }
    const company = { ...account, outletId: undefined }
    expect(
      settlementFormSchema.safeParse({ company, outletAccounts: [account, account] }).success,
    ).toBe(false)
    expect(settlementFormSchema.safeParse({ company, outletAccounts: [account] }).success).toBe(
      true,
    )
  })
})

describe('sample data', () => {
  it('passes every step’s rules once the files are attached', () => {
    expect(companyFormSchema.safeParse(sampleCompany()).success).toBe(true)
    // Files can't be made up, so the sample leaves them for the user
    expect(sampleShareholders().registrationCertificate).toBeNull()
    expect(
      shareholdersFormSchema.safeParse({
        ...sampleShareholders(),
        registrationCertificate: uploadedDoc,
        panVatCertificate: uploadedDoc,
      }).success,
    ).toBe(true)
    expect(contactsFormSchema.safeParse(sampleContacts()).success).toBe(true)
    expect(outletsFormSchema.safeParse(sampleOutlets()).success).toBe(true)
    expect(businessFormSchema.safeParse(sampleBusiness()).success).toBe(true)
    const settlement = sampleSettlement(saved)
    settlement.company.cheque = uploadedDoc
    for (const a of settlement.outletAccounts) a.cheque = uploadedDoc
    expect(settlementFormSchema.safeParse(settlement).success).toBe(true)
  })
})

describe('saved onboarding → form', () => {
  it('turns saved details back into form values that pass', () => {
    const defaults = shareholdersDefaults(saved)
    expect(shareholdersFormSchema.safeParse(defaults).success).toBe(true)
    // Stored files can be downloaded again
    expect(defaults.registrationCertificate?.path).toBe('registration')
    expect(defaults.panVatCertificate?.path).toBe('pan-vat')
    expect(outletsDefaults(saved).branches[0]?.outlets[0]?.terminals).toBe('TID-01, TID-02')
    expect(outletsFormSchema.safeParse(outletsDefaults(saved)).success).toBe(true)
    expect(outletChoices(saved)).toEqual([{ id: 'o1', label: 'New Road (Kathmandu)' }])
  })

  it('starts empty steps with one blank row', () => {
    const blank = {
      ...saved,
      branches: [],
      shareholders: { ...saved.shareholders, shareholders: [] },
    }
    expect(shareholdersDefaults(blank).shareholders).toHaveLength(1)
    expect(outletsDefaults(blank).branches).toHaveLength(1)
  })
})

const doc = { fileName: 'file.pdf', contentType: 'application/pdf', sizeBytes: 1000 }
const storedDoc = { ...doc, stored: true }
const uploadedDoc = { ...doc, uploadId: 'u1' }
const saved: MerchantOnboarding = {
  id: 'm1',
  status: 'draft',
  completedSteps: ['company'],
  company: {
    name: 'Everest Mart',
    merchantCode: 'MER-0002',
    panNumber: '987654321',
    registrationNumber: 'REG-1',
    registrationDate: '2015-04-14',
    phoneNumber: '9801234567',
    email: 'accounts@everest.test',
  },
  shareholders: {
    shareholders: [
      { name: 'Ram Thapa', sharePercent: 100, phoneNumber: '9801234567', email: 'ram@x.test' },
    ],
    registrationCertificate: storedDoc,
    panVatCertificate: storedDoc,
  },
  contacts: { sales: null, operations: null, finance: null },
  branches: [
    {
      id: 'b1',
      name: 'Kathmandu',
      contactNumber: '01-4412345',
      outlets: [
        {
          id: 'o1',
          name: 'New Road',
          contactNumber: '9801234567',
          terminals: ['TID-01', 'TID-02'],
        },
      ],
    },
  ],
  business: null,
  settlement: { company: null, outletAccounts: [] },
}
