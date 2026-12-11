import { render, screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { DashboardPlanTab } from './DashboardPlanTab';

describe('DashboardPlanTab', () => {
  it('marks the current plan, and offers no way to buy the others', () => {
    render(<DashboardPlanTab theme="light" plan="free" />);

    const plan = (name: string) => within(screen.getByRole('article', { name: `${name} plan` }));
    expect(plan('Free').getByText('Current plan')).toBeInTheDocument();
    expect(plan('Pro').getByText('Coming soon')).toBeInTheDocument();
    expect(plan('Premium').getByText('Coming soon')).toBeInTheDocument();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });
});
