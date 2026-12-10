import { useQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { ArrowLeft } from 'lucide-react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { toast } from '@/components/ui/toast'
import {
  BusinessStep,
  businessDefaults,
  CompanyStep,
  ContactsStep,
  contactsDefaults,
  nextStep,
  ONBOARDING_STEPS,
  onboardingQueryOptions,
  onboardingSearchSchema,
  OnboardingSteps,
  OutletsStep,
  outletsDefaults,
  MerchantFilesProvider,
  previousStep,
  ReviewStep,
  SettlementStep,
  settlementDefaults,
  ShareholdersStep,
  shareholdersDefaults,
  useApproveMerchant,
  useSaveOnboardingStep,
  useStartOnboarding,
  useSubmitOnboarding,
  useUnsavedChangesGuard,
  type CompanyFormValues,
  type MerchantOnboarding,
  type OnboardingStepKey,
  type SavableStep,
} from '@/features/merchants'
import { sessionQueryOptions } from '@/features/auth/api'
import { PERMISSIONS, requirePermission } from '@/features/permissions'
import { formErrorsFrom, type FormErrors } from '@/lib/form-errors'

export const Route = createFileRoute('/_app/merchants/onboarding')({
  validateSearch: onboardingSearchSchema,
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.MERCHANTS_MANAGE),
  loaderDeps: ({ search }) => ({ id: search.id }),
  loader: ({ context, deps }) =>
    deps.id ? context.queryClient.ensureQueryData(onboardingQueryOptions(deps.id)) : null,
  component: OnboardingPage,
})

const SAVED_MESSAGE: Record<SavableStep, string> = {
  company: 'Company details saved',
  shareholders: 'Shareholders saved',
  contacts: 'Contacts saved',
  outlets: 'Branches and outlets saved',
  business: 'Business details saved',
  settlement: 'Settlement accounts saved',
}

function OnboardingPage() {
  const { id, step: requested = 'company' } = Route.useSearch()
  const navigate = Route.useNavigate()
  const { data: onboarding, isPending } = useQuery({
    ...onboardingQueryOptions(id ?? ''),
    enabled: !!id,
  })
  const startOnboarding = useStartOnboarding()
  const saveStep = useSaveOnboardingStep()
  const submitOnboarding = useSubmitOnboarding()
  const approveMerchant = useApproveMerchant()
  // Only Fintara approves
  const { data: user } = useQuery(sessionQueryOptions)
  const isFintara = user?.userType === 'super-admin'

  // Leaving a step with unsaved changes asks first; "Save and continue" moves on freely
  const guard = useUnsavedChangesGuard()

  // A new merchant always starts with the company
  const step: OnboardingStepKey = id ? requested : 'company'
  const current = ONBOARDING_STEPS.find((s) => s.key === step) ?? ONBOARDING_STEPS[0]

  // Steps are in the URL, so the browser's back button and a refresh keep your place
  const goTo = (next: OnboardingStepKey, merchantId = id) =>
    void navigate({ search: { id: merchantId, step: next } })
  const back = previousStep(step)
  const goBack = back ? () => goTo(back) : undefined
  const goNext = () => goTo(nextStep(step))
  const backToMerchants = () => void navigate({ to: '/merchants' })

  /** "Save and continue": saves this step to the server, then opens the next one */
  const save = async (savedStep: SavableStep, body: unknown): Promise<FormErrors | void> => {
    try {
      const saved =
        id === undefined
          ? await startOnboarding.mutateAsync(body as CompanyFormValues)
          : await saveStep.mutateAsync({ id, step: savedStep, body })
      toast.success(id ? SAVED_MESSAGE[savedStep] : `${saved.company.name} saved as a draft`)
      guard.allowNextNavigation()
      goTo(nextStep(savedStep), saved.id)
    } catch (error) {
      return formErrorsFrom(error)
    }
  }

  const runAction = async (action: () => Promise<MerchantOnboarding>, done: string) => {
    try {
      await action()
      toast.success(done)
    } catch (error) {
      const failure = formErrorsFrom(error)
      toast.error(
        failure.root ?? Object.values(failure.fields)[0] ?? "That didn't work. Try again.",
      )
    }
  }

  // Details stay editable after approval: this is where a merchant's details are changed
  const common = { readOnly: false, onBack: goBack, onNext: goNext, onDirtyChange: guard.setDirty }

  const body = () => {
    if (id && (isPending || !onboarding)) {
      return (
        <div className="flex flex-col gap-4">
          <Skeleton className="h-10 w-full" />
          <Skeleton className="h-10 w-full" />
          <Skeleton className="h-10 w-2/3" />
        </div>
      )
    }
    const key = `${onboarding?.id ?? 'new'}-${step}`
    if (step === 'company' || !onboarding) {
      return (
        <CompanyStep
          key={key}
          {...common}
          onBack={undefined}
          defaultValues={
            onboarding
              ? {
                  ...onboarding.company,
                  registrationDate: onboarding.company.registrationDate ?? '',
                }
              : undefined
          }
          onSave={(values) => save('company', values)}
        />
      )
    }
    switch (step) {
      case 'shareholders':
        return (
          <ShareholdersStep
            key={key}
            {...common}
            defaultValues={shareholdersDefaults(onboarding)}
            onSave={(values) => save('shareholders', values)}
          />
        )
      case 'contacts':
        return (
          <ContactsStep
            key={key}
            {...common}
            defaultValues={contactsDefaults(onboarding)}
            onSave={(values) => save('contacts', values)}
          />
        )
      case 'outlets':
        return (
          <OutletsStep
            key={key}
            {...common}
            defaultValues={outletsDefaults(onboarding)}
            onSave={(values) => save('outlets', values)}
          />
        )
      case 'business':
        return (
          <BusinessStep
            key={key}
            {...common}
            defaultValues={businessDefaults(onboarding)}
            onSave={(values) => save('business', values)}
          />
        )
      case 'settlement':
        return (
          <SettlementStep
            key={key}
            {...common}
            onboarding={onboarding}
            defaultValues={settlementDefaults(onboarding)}
            onSave={(values) => save('settlement', values)}
          />
        )
      case 'review':
        return (
          <ReviewStep
            onboarding={onboarding}
            onEdit={goTo}
            onBack={() => goTo('settlement')}
            submitting={submitOnboarding.isPending}
            onSubmit={() =>
              void runAction(
                () => submitOnboarding.mutateAsync(onboarding.id),
                `${onboarding.company.name} submitted for approval`,
              )
            }
            approving={approveMerchant.isPending}
            onApprove={
              isFintara
                ? () =>
                    void runAction(
                      () => approveMerchant.mutateAsync(onboarding.id),
                      `${onboarding.company.name} approved and active`,
                    )
                : undefined
            }
          />
        )
    }
  }

  return (
    <Page
      title={onboarding ? onboarding.company.name : 'Merchant onboarding'}
      actions={
        <Button variant="outline" onClick={backToMerchants}>
          <ArrowLeft /> Merchants
        </Button>
      }
    >
      <div className="grid gap-6 md:grid-cols-[15rem_1fr]">
        <OnboardingSteps
          current={current.key}
          completed={onboarding?.completedSteps ?? []}
          started={!!id}
          onSelect={(s) => goTo(s)}
        />

        <section aria-labelledby="step-title" className="min-w-0">
          <h2 id="step-title" className="text-lg font-semibold">
            {current.label}
          </h2>
          <p className="mb-5 text-sm text-muted">{current.hint}</p>
          {/* Steps 2 and 6 upload files for this merchant (it exists once step 1 is saved) */}
          {id ? <MerchantFilesProvider merchantId={id}>{body()}</MerchantFilesProvider> : body()}
        </section>
      </div>

      <ConfirmDialog
        open={guard.blocked}
        onClose={guard.stay}
        onConfirm={guard.leave}
        title="Leave without saving?"
        description="You've changed this step but haven't saved it. Leave now and those changes are lost. To keep them, stay and click Save and continue."
        confirmLabel="Leave without saving"
        tone="danger"
      />
    </Page>
  )
}
