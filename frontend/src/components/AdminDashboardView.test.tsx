import { fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import AdminDashboardView from './AdminDashboardView'

function renderAdmin() {
  const props = { onToggleTheme: vi.fn(), onExit: vi.fn(), onNotify: vi.fn() }
  render(<AdminDashboardView theme="dark" {...props} />)
  return props
}

const click = (name: string | RegExp) => fireEvent.click(screen.getByRole('button', { name }))
const type = (label: string, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } })
const rowCount = () => within(screen.getByRole('table')).getAllByRole('row').length - 1

describe('AdminDashboardView', () => {
  it('opens on Health, labelled as sample data', () => {
    renderAdmin()
    expect(screen.getByText('Sample data · changes are not saved')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Health' })).toHaveAttribute('aria-current', 'page')
    expect(screen.getByRole('region', { name: 'Total users' })).toHaveTextContent('7')
    expect(screen.getByText('3 issues')).toBeInTheDocument()
  })

  it('counts emails and new users for the chosen period', () => {
    renderAdmin()
    const emails = screen.getByRole('region', { name: 'Emails' })
    expect(emails).toHaveTextContent('3 sent')
    expect(emails).toHaveTextContent('1 failed')
    type('Period', 'Last 7 days')
    expect(emails).toHaveTextContent('8 sent')
    expect(emails).toHaveTextContent('2 failed')
    expect(screen.getByRole('region', { name: 'Total users' })).toHaveTextContent('2 new')
  })

  it('shows which companies failed in a fetch run', () => {
    renderAdmin()
    click('View the last fetch run')
    expect(screen.getByRole('dialog', { name: 'Today, morning run' })).toHaveTextContent(
      'Nexus Platform, PayNimbus, TechVantage'
    )
  })

  it('opens the failing companies and the users with a failed email', () => {
    renderAdmin()
    click('Open failing companies')
    expect(rowCount()).toBe(2)
    click('Health')
    click('Open users with a failed email')
    expect(rowCount()).toBe(2)
    expect(screen.getByRole('button', { name: 'Meera Iyer' })).toBeInTheDocument()
    // The menu always opens the full list.
    click('Users')
    expect(screen.getByRole('button', { name: 'All' })).toHaveAttribute('aria-pressed', 'true')
  })

  it('stops flagging a failing company once it is inactive', () => {
    renderAdmin()
    click('Open failing companies')
    fireEvent.click(screen.getByRole('switch', { name: 'Fetch jobs from PayNimbus' }))
    expect(rowCount()).toBe(1)
    click('Health')
    expect(screen.getByText('1 company failed 5 or more times in a row')).toBeInTheDocument()
    expect(screen.getByText('Set PayNimbus to inactive')).toBeInTheDocument()
  })

  it('searches and pages through companies', () => {
    renderAdmin()
    click('Catalog')
    expect(rowCount()).toBe(5)
    click('Next page')
    expect(screen.getByText('Showing 6–10 of 10 companies')).toBeInTheDocument()
    type('Search companies', 'orbit')
    expect(screen.getByText('Showing 1–1 of 1 companies')).toBeInTheDocument()
    type('Search companies', 'nothing')
    expect(screen.getByText('No companies match.')).toBeInTheDocument()
  })

  it('checks a new company, then adds it', () => {
    const { onNotify } = renderAdmin()
    click('Catalog')
    click('Add company')
    click('Save')
    expect(screen.getByText('Enter the company name.')).toBeInTheDocument()

    type('Company name', 'acme labs')
    type('Greenhouse board slug', 'cloudscale')
    type('Website (optional)', 'example.com')
    click('Save')
    expect(screen.getByText('This company is already in the catalog.')).toBeInTheDocument()
    expect(screen.getByText('Another company uses this board.')).toBeInTheDocument()
    expect(screen.getByText('Enter a full address, starting with https://')).toBeInTheDocument()

    type('Company name', 'New Co')
    type('Greenhouse board slug', ' NewCo ')
    type('Website (optional)', '')
    click('Save')
    expect(onNotify).toHaveBeenCalledWith('Added company New Co.')
    const row = screen.getByRole('row', { name: /New Co/ })
    expect(row).toHaveTextContent('newco')
    expect(row).toHaveTextContent('Not yet')
  })

  it('moves focus into the edit form and back', () => {
    renderAdmin()
    click('Catalog')
    const edit = screen.getByRole('button', { name: 'Edit Acme Labs' })
    edit.focus()
    fireEvent.click(edit)
    expect(screen.getByRole('heading', { name: 'Edit company' })).toHaveFocus()
    expect(screen.getByLabelText('Company name')).toHaveValue('Acme Labs')
    click('Cancel')
    expect(edit).toHaveFocus()
  })

  it('edits the keywords of a role', () => {
    const { onNotify } = renderAdmin()
    click('Catalog')
    click('Roles')
    click('Edit QA Engineer')
    type('Title keywords', ' , ')
    click('Save')
    expect(screen.getByText('Enter at least one keyword.')).toBeInTheDocument()
    type('Title keywords', 'SDET, tester, sdet')
    click('Save')
    expect(onNotify).toHaveBeenCalledWith('Updated role QA Engineer.')
    expect(screen.getByText('sdet · tester')).toBeInTheDocument()
  })

  it('filters users by plan and status', () => {
    renderAdmin()
    click('Users')
    click('Premium')
    expect(rowCount()).toBe(1)
    click('Unsubscribed')
    expect(screen.getByRole('button', { name: 'Vikram Reddy' })).toBeInTheDocument()
    expect(rowCount()).toBe(1)
  })

  it("changes a user's plan, admin access and status", () => {
    renderAdmin()
    click('Users')
    click('Priya Sharma')
    const panel = screen.getByRole('complementary', { name: 'Priya Sharma' })
    expect(panel).toHaveTextContent('7:30 AM, 1:30 PM, 6:30 PM')

    fireEvent.change(within(panel).getByLabelText('Plan'), { target: { value: 'free' } })
    // Free allows one alert a day.
    expect(panel).not.toHaveTextContent('1:30 PM')
    click('Make admin')
    expect(panel).toHaveTextContent('Active · Admin')
    click('Disable user')
    expect(panel).toHaveTextContent('Disabled · Admin')

    click('Health')
    expect(screen.getByText('Changed the plan of Priya Sharma to free')).toBeInTheDocument()
    expect(screen.getByText('Made Priya Sharma an admin')).toBeInTheDocument()
    expect(screen.getByText('Disabled user Priya Sharma')).toBeInTheDocument()
  })

  it('has buttons for the theme and for leaving', () => {
    const { onToggleTheme, onExit } = renderAdmin()
    click('Light mode')
    expect(onToggleTheme).toHaveBeenCalledWith('light')
    click('User view')
    expect(onExit).toHaveBeenCalled()
  })
})
