import { fireEvent, render, screen, within } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { downloadCsv } from '../lib/download'
import AdminSampleTabs from './AdminSampleTabs'

vi.mock('../lib/download', () => ({ downloadCsv: vi.fn(), downloadJson: vi.fn() }))

const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))
const region = (name: string) => screen.getByRole('region', { name })

describe('Admin insights on sample data', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    render(<AdminSampleTabs theme="dark" onNotify={vi.fn()} />)
  })

  it('says that the data is made up', () => {
    expect(screen.getByText(/Sample data · local development only/)).toBeInTheDocument()
  })

  it('works out the revenue figures from the monthly subscriptions', () => {
    // 38 Pro at ₹200 and 8 Premium at ₹1,000.
    expect(region('Monthly recurring revenue')).toHaveTextContent('₹15,600')
    expect(region('Monthly recurring revenue')).toHaveTextContent('+₹3,400 vs last month')
    expect(region('Paid users')).toHaveTextContent('46')
    expect(region('Churn')).toHaveTextContent('3 of 37 cancelled')
    expect(region('Free to paid')).toHaveTextContent('46 · 18.5%')
  })

  it('shows the values of the column under the pointer, and all of them as a table', () => {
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
    click('Performance')
    expect(region('Successful fetch runs')).toHaveTextContent('38 of 42 in 14 days')
    expect(screen.getByTitle('Dec 1, afternoon: Failed')).toBeInTheDocument()
    expect(within(region('Top companies')).getAllByRole('listitem')[0]).toHaveTextContent(
      'Brightpath Digital88'
    )
  })

  it('exports the open section', () => {
    click('Performance')
    click('Export CSV')
    expect(downloadCsv).toHaveBeenCalledWith(
      'fletchwise-performance-sample.csv',
      expect.arrayContaining([['Dec 9', 192, 34, 38, 149, 103]])
    )
  })
})
