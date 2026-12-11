import { render, screen, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ChoosePlanStep } from './ChoosePlanStep';
import { DashboardPlanTab } from './DashboardPlanTab';

afterEach(() => {
  vi.unstubAllEnvs();
});

describe('DashboardPlanTab', () => {
  it('marks the current plan, and offers no way to buy the others', () => {
    render(<DashboardPlanTab theme="light" plan="free" />);

    const plan = (name: string) => within(screen.getByRole('article', { name: `${name} plan` }));
    expect(plan('Free').getByText('Current plan')).toBeInTheDocument();
    expect(plan('Pro').getByText('Coming soon')).toBeInTheDocument();
    expect(plan('Premium').getByText('Coming soon')).toBeInTheDocument();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it.each([false, true])('shows the same features as onboarding, with resumes on: %s', (isOn) => {
    vi.stubEnv('VITE_RESUME_ENABLED', String(isOn));
    const features = () =>
      screen.getAllByRole('listitem').map((item) => item.textContent?.replace(' Coming soon', ''));
    const { unmount } = render(<DashboardPlanTab theme="light" plan="free" />);
    const inDashboard = features();
    unmount();
    render(
      <ChoosePlanStep firstName="" selectedPlan={null} onSelectPlan={vi.fn()} onBack={vi.fn()} />
    );

    expect(features()).toEqual(inDashboard);
    expect(inDashboard.includes('Resume fit insights')).toBe(isOn);
  });
});
