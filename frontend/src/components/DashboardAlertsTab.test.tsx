import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import type { RecentAlert } from '../api/dashboard';
import type { AlertSlot } from './AlertsStep';
import { DashboardAlertsTab } from './DashboardAlertsTab';

function renderTab(
  enabled: boolean,
  recentAlerts: RecentAlert[] = [],
  {
    slots = ['morning'],
    maxSlots = 1,
    onDemand = false,
    onDemandPending = false,
    unsubscribed = false,
  }: { slots?: AlertSlot[]; maxSlots?: number; onDemand?: boolean; onDemandPending?: boolean; unsubscribed?: boolean } = {}
) {
  const onEnabledChange = vi.fn();
  const onSlotsChange = vi.fn();
  const onSendNow = vi.fn(() => Promise.resolve());
  render(
    <DashboardAlertsTab
      theme="dark"
      email="asha@example.com"
      enabled={enabled}
      unsubscribed={unsubscribed}
      recentAlerts={recentAlerts}
      onDemandPending={onDemandPending}
      onEnabledChange={onEnabledChange}
      slots={slots}
      maxSlots={maxSlots}
      isSaving={false}
      onSlotsChange={onSlotsChange}
      onDemand={onDemand}
      onSendNow={onSendNow}
    />
  );
  return Object.assign(onEnabledChange, { onSlotsChange, onSendNow });
}

describe('DashboardAlertsTab', () => {
  it('says the on-demand email is on its way until it is sent, and does not ask again', () => {
    renderTab(true, [], { slots: ['morning'], maxSlots: 3, onDemand: true, onDemandPending: true });
    expect(screen.getByRole('status')).toHaveTextContent('Your on-demand email is on its way');
    expect(screen.getByRole('button', { name: 'Send me new jobs now' })).toBeDisabled();
  });

  it('shows no on-the-way note when nothing was asked for', () => {
    renderTab(true, [], { slots: ['morning'], maxSlots: 3, onDemand: true });
    expect(screen.queryByText(/on its way/)).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Send me new jobs now' })).toBeEnabled();
  });

  it('pauses alerts that are on', () => {
    const onEnabledChange = renderTab(true);
    const toggle = screen.getByRole('switch', { name: 'Job alerts' });
    expect(toggle).toBeChecked();
    expect(screen.getByText('On, sent to asha@example.com')).toBeInTheDocument();

    fireEvent.click(toggle);
    expect(onEnabledChange).toHaveBeenCalledWith(false);
  });

  it('tells an unsubscribed user why the alerts are off', () => {
    renderTab(false, [], { unsubscribed: true });
    expect(screen.getByText(/You unsubscribed from our emails/)).toBeInTheDocument();
    expect(screen.queryByText('Paused')).not.toBeInTheDocument();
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
    expect(screen.getByText('Pro and Premium include 3 times a day')).toBeInTheDocument();
  });

  it('lets a paid plan choose its alert times, earliest first', () => {
    const { onSlotsChange } = renderTab(true, [], { slots: ['evening'], maxSlots: 3 });
    expect(screen.getByText('1 of 3 chosen')).toBeInTheDocument();
    // The only time cannot be switched off.
    expect(screen.getByRole('checkbox', { name: /Evening/ })).toBeDisabled();

    fireEvent.click(screen.getByRole('checkbox', { name: /Morning/ }));
    expect(onSlotsChange).toHaveBeenCalledWith(['morning', 'evening']);
  });

  it('lets Premium ask for an email now, and not other plans or paused alerts', async () => {
    const { onSendNow } = renderTab(true, [], { onDemand: true });
    fireEvent.click(screen.getByRole('button', { name: 'Send me new jobs now' }));
    expect(onSendNow).toHaveBeenCalledOnce();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Send me new jobs now' })).toBeEnabled());
    cleanup();

    renderTab(true);
    expect(screen.getByRole('button', { name: 'Send me new jobs now' })).toBeDisabled();
    expect(screen.getByText('Premium can ask for an email with new jobs at any time.')).toBeInTheDocument();
    cleanup();

    renderTab(false, [], { onDemand: true });
    expect(screen.getByRole('button', { name: 'Send me new jobs now' })).toBeDisabled();
  });

  it('names an on-demand email in the recent alerts', () => {
    renderTab(true, [{ id: 3, slot: 'on_demand', sentAt: '2026-12-11T05:00:00Z', jobCount: 2 }]);
    expect(screen.getAllByRole('listitem')[0].textContent).toMatch(/^On-demand email.*2 jobs$/);
  });

  it('allows no more times than the plan includes', () => {
    const { onSlotsChange } = renderTab(true, [], { slots: ['morning', 'afternoon'], maxSlots: 2 });
    expect(screen.getByRole('checkbox', { name: /Evening/ })).toBeDisabled();
    fireEvent.click(screen.getByRole('checkbox', { name: /Afternoon/ }));
    expect(onSlotsChange).toHaveBeenCalledWith(['morning']);
  });
});
