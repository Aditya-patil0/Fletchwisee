import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import type { RecentAlert } from '../api/dashboard';
import { DashboardAlertsTab } from './DashboardAlertsTab';

function renderTab(enabled: boolean, recentAlerts: RecentAlert[] = []) {
  const onEnabledChange = vi.fn();
  render(
    <DashboardAlertsTab
      theme="dark"
      email="asha@example.com"
      enabled={enabled}
      recentAlerts={recentAlerts}
      onEnabledChange={onEnabledChange}
    />
  );
  return onEnabledChange;
}

describe('DashboardAlertsTab', () => {
  it('pauses alerts that are on', () => {
    const onEnabledChange = renderTab(true);
    const toggle = screen.getByRole('switch', { name: 'Job alerts' });
    expect(toggle).toBeChecked();
    expect(screen.getByText('On, sent to asha@example.com')).toBeInTheDocument();

    fireEvent.click(toggle);
    expect(onEnabledChange).toHaveBeenCalledWith(false);
  });

  it('resumes alerts that are paused', () => {
    const onEnabledChange = renderTab(false);
    expect(screen.getByText('Paused')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('switch', { name: 'Job alerts' }));
    expect(onEnabledChange).toHaveBeenCalledWith(true);
  });

  it('lists the emails that were sent', () => {
    renderTab(true, [
      { id: 2, slot: 'morning', sentAt: '2026-12-11T02:00:00Z', jobCount: 4 },
      { id: 1, slot: 'evening', sentAt: '2026-12-10T13:00:00Z', jobCount: 1 },
    ]);
    const items = screen.getAllByRole('listitem').map((item) => item.textContent);
    expect(items[0]).toMatch(/^Morning email.*4 jobs$/);
    expect(items[1]).toMatch(/^Evening email.*1 job$/);
    expect(screen.queryByText('No alerts sent yet')).not.toBeInTheDocument();
  });

  it('includes only the morning email', () => {
    renderTab(true);
    expect(screen.getByText('No alerts sent yet')).toBeInTheDocument();
    const included = screen.getAllByRole('checkbox', { checked: true });
    expect(included.map((option) => option.textContent)).toEqual(['Email', 'Morning7:30 AM']);
    expect(screen.getAllByRole('checkbox', { checked: false })).toHaveLength(4);
  });
});
