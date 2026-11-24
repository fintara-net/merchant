import { useState } from 'react'
import { CashStep } from './cash-step'
import { ClosedStep } from './closed-step'
import { DoneStep } from './done-step'
import { hasPendingRevisedOffer } from '../format'
import { RevisedOfferStep } from './revised-offer-step'
import { DownPaymentStep } from './down-payment-step'
import { OtpStep } from './otp-step'
import { QrStep } from './qr-step'
import type { StepProps } from './step-props'
import { WaitStep } from './wait-step'

/** The screen for the application's current stage, from the code to the receipt */
export function ApplicationSteps(props: StepProps) {
  // Pop up a rejection that arrives while the page is open, not when reopening an old one
  const stage = props.app.stage
  const [seenStage, setSeenStage] = useState(stage)
  const [announceRejection, setAnnounceRejection] = useState(false)
  if (stage !== seenStage) {
    setSeenStage(stage)
    if (stage === 'REJECTED') setAnnounceRejection(true)
  }

  switch (stage) {
    case 'OTP_SENT':
      return <OtpStep key={stage} {...props} />
    case 'BANK_REVIEW':
    case 'BOOKING':
      return <WaitStep key={stage} {...props} />
    case 'PRE_APPROVED':
      // A partial approval waits for the store to accept the revised offer first
      return hasPendingRevisedOffer(props.app) ? (
        <RevisedOfferStep key="revised-offer" {...props} />
      ) : (
        <DownPaymentStep key={stage} {...props} />
      )
    case 'DOWN_PAYMENT_PENDING':
      return <QrStep key={stage} {...props} />
    case 'CASH_PENDING':
      return <CashStep key={stage} {...props} />
    case 'BOOKED':
      return <DoneStep key={stage} {...props} />
    case 'REJECTED':
    case 'CANCELLED':
      return <ClosedStep key={stage} {...props} announce={announceRejection} />
  }
}
