import { fireEvent, render, screen, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { NO_BILLING, type Billing } from '../api/dashboard';
import { ChoosePlanStep } from './ChoosePlanStep';
import { DashboardPlanTab } from './DashboardPlanTab';


const RUNNING: Billing = {
  subscription: { plan: 'pro', status: 'active', periodEnd: '2027-01-12T00:00:00Z', cancelAtPeriodEnd: false },
};

function renderTab(
  props: Partial<React.ComponentProps<typeof DashboardPlanTab>> = {}
) {
  render(
    <DashboardPlanTab
      theme="light"
      plan="free"
      email="asha@example.com"
      billing={NO_BILLING}
      {...props}
    />
  );
}

const planCard = (name: string) => within(screen.getByRole('article', { name: `${name} plan` }));

afterEach(() => {
  vi.unstubAllEnvs();
  vi.restoreAllMocks();
});

describe('DashboardPlanTab', () => {
  it('marks the current plan, and offers no way to buy the others while payments are not set up', () => {
    renderTab();

    expect(planCard('Free').getByText('Current plan')).toBeInTheDocument();
    expect(planCard('Pro').getByText('Coming soon')).toBeInTheDocument();
    expect(planCard('Premium').getByText('Coming soon')).toBeInTheDocument();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });

  it('asks for the same email, then sends the user to the hosted payment page of a plan with a payment link', () => {
    vi.stubEnv('VITE_PAYMENT_LINK_PRO', 'https://rzp.io/rzp/pro-test');
    vi.stubEnv('VITE_PAYMENT_LINK_PREMIUM', 'http://not-https.example/premium');
    const assign = vi.fn();
    vi.spyOn(window, 'location', 'get').mockReturnValue({ ...window.location, assign } as unknown as Location);
    renderTab();

    // Only https links count, so a wrong value cannot send users anywhere else.
    expect(planCard('Premium').getByText('Coming soon')).toBeInTheDocument();

    fireEvent.click(planCard('Pro').getByRole('button', { name: 'Upgrade to Pro' }));
    const dialog = within(screen.getByRole('dialog'));
    expect(dialog.getByText('Use the same email to pay')).toBeInTheDocument();
    expect(dialog.getByText('asha@example.com')).toBeInTheDocument();
    expect(assign).not.toHaveBeenCalled();

    fireEvent.click(dialog.getByRole('button', { name: 'OK' }));
    expect(assign).toHaveBeenCalledWith('https://rzp.io/rzp/pro-test');
  });

  it('opens the email note at once for a paid plan chosen in onboarding', () => {
    vi.stubEnv('VITE_PAYMENT_LINK_PRO', 'https://rzp.io/rzp/pro-test');
    const onCheckoutOpened = vi.fn();
    renderTab({ checkoutPlan: 'pro', onCheckoutOpened });

    expect(screen.getByRole('dialog')).toHaveTextContent('asha@example.com');
    expect(onCheckoutOpened).toHaveBeenCalled();
  });

  it('never says "Coming soon" for a plan the user already has the features of', () => {
    renderTab({ plan: 'premium' });

    expect(planCard('Premium').getByText('Current plan')).toBeInTheDocument();
    expect(planCard('Free').getByText('Included in your plan')).toBeInTheDocument();
    expect(planCard('Pro').getByText('Included in your plan')).toBeInTheDocument();
    expect(screen.queryByText('Coming soon')).not.toBeInTheDocument();
    expect(screen.queryByText('Paid plans are coming soon.')).not.toBeInTheDocument();
  });

  it('offers only the plans that have a payment link', () => {
    vi.stubEnv('VITE_PAYMENT_LINK_PRO', 'https://rzp.io/rzp/pro-test');
    renderTab();

    expect(planCard('Pro').getByRole('button', { name: 'Upgrade to Pro' })).toBeInTheDocument();
    expect(planCard('Premium').getByText('Coming soon')).toBeInTheDocument();
  });

  it.each([false, true])('shows the same features as onboarding, with resumes on: %s', (isOn) => {
    vi.stubEnv('VITE_RESUME_ENABLED', String(isOn));
    const features = () =>
      screen.getAllByRole('listitem').map((item) => item.textContent?.replace(' Coming soon', ''));
    const { unmount } = render(
      <DashboardPlanTab
        theme="light"
        plan="free"
        email=""
        billing={NO_BILLING}
      />
    );
    const inDashboard = features();
    unmount();
    render(
      <ChoosePlanStep
        firstName=""
        selectedPlan={null}
        availablePlans={[]}
        onSelectPlan={vi.fn()}
        onBack={vi.fn()}
      />
    );

    expect(features()).toEqual(inDashboard);
    expect(inDashboard.includes('Resume fit insights')).toBe(isOn);
  });

  it('shows the plan that is running and that it does not renew', () => {
    renderTab({ plan: 'pro', billing: RUNNING });

    expect(screen.getByRole('status')).toHaveTextContent(
      'Your Pro plan is active until 12 Jan 2027. It does not renew; you can pay again after it ends.'
    );
    expect(screen.queryByRole('button', { name: /^Upgrade/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /cancel/i })).not.toBeInTheDocument();
    expect(screen.queryByText(/AutoPay/)).not.toBeInTheDocument();
  });

  it('offers no monthly or yearly switch', () => {
    vi.stubEnv('VITE_PAYMENT_LINK_PRO', 'https://rzp.io/rzp/pro-test');
    renderTab();

    expect(screen.queryByRole('group', { name: 'Billing period' })).not.toBeInTheDocument();
  });
});
