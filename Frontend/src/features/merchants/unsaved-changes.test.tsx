import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  Outlet,
  RouterProvider,
  useRouter,
} from '@tanstack/react-router'
import { describe, expect, it } from 'vitest'
import { CompanyStep } from './components/company-step'
import { useUnsavedChangesGuard } from './use-unsaved-changes-guard'

/** A page wired like onboarding: the real step 1 form, guarded against leaving unsaved */
function FormPage() {
  const guard = useUnsavedChangesGuard()
  const router = useRouter()
  return (
    <div>
      <CompanyStep
        readOnly={false}
        onNext={() => {}}
        onDirtyChange={guard.setDirty}
        onSave={async () => {
          guard.allowNextNavigation()
          await router.navigate({ to: '/next' as never })
        }}
      />
      {guard.blocked && (
        <div role="alertdialog">
          Leave without saving?
          <button onClick={guard.stay}>Stay</button>
          <button onClick={guard.leave}>Leave</button>
        </div>
      )}
    </div>
  )
}

function renderPage() {
  const root = createRootRoute({ component: Outlet })
  const routeTree = root.addChildren([
    createRoute({ getParentRoute: () => root, path: '/', component: FormPage }),
    createRoute({ getParentRoute: () => root, path: '/next', component: () => <p>Next page</p> }),
  ])
  const router = createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: ['/'] }),
  })
  render(<RouterProvider router={router} />)
  // Elsewhere in the app: a sidebar link, Back, or the browser's back button
  const leave = () =>
    act(() => {
      void router.navigate({ to: '/next' as never })
    })
  return { leave }
}

describe('leaving an onboarding step', () => {
  it('goes straight away when nothing was changed', async () => {
    const { leave } = renderPage()
    await screen.findByLabelText('Company name')

    leave()

    expect(await screen.findByText('Next page')).toBeInTheDocument()
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  })

  it('asks first when a change is unsaved, and can stay or leave', async () => {
    const user = userEvent.setup()
    const { leave } = renderPage()
    await user.type(await screen.findByLabelText('Company name'), 'Everest Mart')

    leave()
    expect(await screen.findByRole('alertdialog')).toBeInTheDocument()

    // Stay keeps the step and what was typed
    await user.click(screen.getByRole('button', { name: 'Stay' }))
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
    expect(screen.getByLabelText('Company name')).toHaveValue('Everest Mart')

    // Asking again, then leaving, goes on
    leave()
    await user.click(await screen.findByRole('button', { name: 'Leave' }))
    expect(await screen.findByText('Next page')).toBeInTheDocument()
  })

  it('treats sample data as unsaved until it is saved', async () => {
    const user = userEvent.setup()
    const { leave } = renderPage()
    await user.click(await screen.findByRole('button', { name: /fill with sample data/i }))

    leave()

    expect(await screen.findByRole('alertdialog')).toBeInTheDocument()
  })

  it('moves on without asking after Save and continue', async () => {
    const user = userEvent.setup()
    renderPage()
    await user.click(await screen.findByRole('button', { name: /fill with sample data/i }))

    await user.click(screen.getByRole('button', { name: 'Save and continue' }))

    expect(await screen.findByText('Next page')).toBeInTheDocument()
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  })
})
