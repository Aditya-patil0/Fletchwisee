import { fireEvent, render, screen, within } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { downloadCsv, downloadJson } from '../lib/download'
import AdminDashboardView from './AdminDashboardView'

vi.mock('../lib/download', () => ({ downloadCsv: vi.fn(), downloadJson: vi.fn() }))

const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))
const region = (name: string) => screen.getByRole('region', { name })

describe('Admin insights, billing and activity log', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    render(
      <AdminDashboardView theme="dark" onToggleTheme={vi.fn()} onExit={vi.fn()} onNotify={vi.fn()} />
    )
  })

  it('works out the revenue figures from the monthly subscriptions', () => {
    click('Insights')
    // 38 Pro at ₹200 and 8 Premium at ₹1,000.
    expect(region('Monthly recurring revenue')).toHaveTextContent('₹15,600')
    expect(region('Monthly recurring revenue')).toHaveTextContent('+₹3,400 vs last month')
    expect(region('Paid users')).toHaveTextContent('46')
    expect(region('Churn')).toHaveTextContent('3 of 37 cancelled')
    expect(region('Free to paid')).toHaveTextContent('46 · 18.5%')
  })

  it('shows the values of the column under the pointer, and all of them as a table', () => {
    click('Insights')
    const chart = region('Monthly revenue')
    expect(chart).toHaveTextContent('Total ₹15,600')
    fireEvent.mouseEnter(within(chart).getAllByTestId('chart-point')[0])
    expect(chart).toHaveTextContent('Total ₹2,800')

    click('Show monthly revenue as a table')
    const rows = within(chart).getAllByRole('row')
    expect(rows).toHaveLength(7)
    expect(rows[6]).toHaveTextContent('Dec₹7,600₹8,000₹15,600')
  })

  it('shows performance, with the top companies from the catalog', () => {
    click('Insights')
    click('Performance')
    expect(region('Successful fetch runs')).toHaveTextContent('38 of 42 in 14 days')
    expect(screen.getByTitle('Dec 1, afternoon: Failed')).toBeInTheDocument()
    expect(within(region('Top companies')).getAllByRole('listitem')[0]).toHaveTextContent(
      'Brightpath Digital88'
    )
  })

  it('exports the open section', () => {
    click('Insights')
    click('Performance')
    click('Export CSV')
    expect(downloadCsv).toHaveBeenCalledWith(
      'fletchwise-performance-sample.csv',
      expect.arrayContaining([['Dec 9', 192, 34, 38, 149, 103]])
    )
  })

  it('shows the plans, and says billing is not built', () => {
    click('Plans & billing')
    expect(screen.getByText(/Billing is coming soon/)).toBeInTheDocument()
    expect(region('Premium')).toHaveTextContent('₹1,000')
    expect(region('Pro')).toHaveTextContent('Users3')
  })

  it('lists a change made in another tab', () => {
    click('Users')
    click('Priya Sharma')
    click('Make admin')
    click('Health')
    click('View all activity')

    const log = region('Activity')
    expect(within(log).getAllByRole('listitem')).toHaveLength(5)
  })

  it('exports only the filtered changes', () => {
    click('Activity log')
    const filters = screen.getByRole('group', { name: 'Filter activity' })
    fireEvent.click(within(filters).getByRole('button', { name: 'Users' }))
    expect(within(region('Activity')).getAllByRole('listitem')).toHaveLength(1)
    click('Export JSON')
    expect(downloadJson).toHaveBeenCalledWith('fletchwise-activity-sample.json', [
      { id: 2, category: 'Users', message: 'Disabled user Sneha Patel', time: '6 d ago' },
    ])
  })
})
