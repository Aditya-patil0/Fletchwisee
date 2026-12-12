import { fireEvent, render, screen, within } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { downloadCsv, downloadJson } from '../lib/download'
import AdminSampleTabs, { type SampleTab } from './AdminSampleTabs'

vi.mock('../lib/download', () => ({ downloadCsv: vi.fn(), downloadJson: vi.fn() }))

const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))
const region = (name: string) => screen.getByRole('region', { name })
const rowCount = () => within(screen.getByRole('table')).getAllByRole('row').length - 1

function renderTab(tab: SampleTab) {
  const props = { theme: 'dark' as const, userFilter: 'All' as const, onNotify: vi.fn() }
  const view = render(<AdminSampleTabs {...props} tab={tab} />)
  return { ...props, openTab: (next: SampleTab) => view.rerender(<AdminSampleTabs {...props} tab={next} />) }
}

describe('Admin sample tabs: users, insights and activity log', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('says that the data is made up', () => {
    renderTab('users')
    expect(screen.getByText(/Sample data · changes are not saved/)).toBeInTheDocument()
  })

  it('filters users by plan and status', () => {
    renderTab('users')
    click('Premium')
    expect(rowCount()).toBe(1)
    click('Unsubscribed')
    expect(screen.getByRole('button', { name: 'Vikram Reddy' })).toBeInTheDocument()
    expect(rowCount()).toBe(1)
  })

  it("changes a user's plan, admin access and status, and logs each change", () => {
    const { openTab } = renderTab('users')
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

    openTab('activity')
    const log = region('Activity')
    expect(log).toHaveTextContent('Changed the plan of Priya Sharma to free')
    expect(log).toHaveTextContent('Made Priya Sharma an admin')
    expect(log).toHaveTextContent('Disabled user Priya Sharma')
  })

  it('works out the revenue figures from the monthly subscriptions', () => {
    renderTab('insights')
    // 38 Pro at ₹200 and 8 Premium at ₹1,000.
    expect(region('Monthly recurring revenue')).toHaveTextContent('₹15,600')
    expect(region('Monthly recurring revenue')).toHaveTextContent('+₹3,400 vs last month')
    expect(region('Paid users')).toHaveTextContent('46')
    expect(region('Churn')).toHaveTextContent('3 of 37 cancelled')
    expect(region('Free to paid')).toHaveTextContent('46 · 18.5%')
  })

  it('shows the values of the column under the pointer, and all of them as a table', () => {
    renderTab('insights')
    const chart = region('Monthly revenue')
    expect(chart).toHaveTextContent('Total ₹15,600')
    fireEvent.mouseEnter(within(chart).getAllByTestId('chart-point')[0])
    expect(chart).toHaveTextContent('Total ₹2,800')

    click('Show monthly revenue as a table')
    const rows = within(chart).getAllByRole('row')
    expect(rows).toHaveLength(7)
    expect(rows[6]).toHaveTextContent('Dec₹7,600₹8,000₹15,600')
  })

  it('shows performance, with the top companies of the sample catalog', () => {
    renderTab('insights')
    click('Performance')
    expect(region('Successful fetch runs')).toHaveTextContent('38 of 42 in 14 days')
    expect(screen.getByTitle('Dec 1, afternoon: Failed')).toBeInTheDocument()
    expect(within(region('Top companies')).getAllByRole('listitem')[0]).toHaveTextContent(
      'Brightpath Digital88'
    )
  })

  it('exports the open section', () => {
    renderTab('insights')
    click('Performance')
    click('Export CSV')
    expect(downloadCsv).toHaveBeenCalledWith(
      'fletchwise-performance-sample.csv',
      expect.arrayContaining([['Dec 9', 192, 34, 38, 149, 103]])
    )
  })

  it('exports only the filtered changes', () => {
    renderTab('activity')
    const filters = screen.getByRole('group', { name: 'Filter activity' })
    fireEvent.click(within(filters).getByRole('button', { name: 'Users' }))
    expect(within(region('Activity')).getAllByRole('listitem')).toHaveLength(1)
    click('Export JSON')
    expect(downloadJson).toHaveBeenCalledWith('fletchwise-activity-sample.json', [
      { id: 2, category: 'Users', message: 'Disabled user Sneha Patel', time: '6 d ago' },
    ])
  })
})
