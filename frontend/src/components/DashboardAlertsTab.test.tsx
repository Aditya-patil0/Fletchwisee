import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { DashboardAlertsTab } from './DashboardAlertsTab';

function renderTab(enabled: boolean) {
  const onEnabledChange = vi.fn();
  render(
    <DashboardAlertsTab
      theme="dark"
      email="asha@example.com"
      enabled={enabled}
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

  it('includes only the morning email', () => {
    renderTab(true);
    const included = screen.getAllByRole('checkbox', { checked: true });
    expect(included.map((option) => option.textContent)).toEqual(['Email', 'Morning7:30 AM']);
    expect(screen.getAllByRole('checkbox', { checked: false })).toHaveLength(4);
  });
});
