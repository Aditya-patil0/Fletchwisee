import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as billingApi from '../api/billing';
import { NO_BILLING, type Billing, type Dashboard } from '../api/dashboard';
import * as dashboardApi from '../api/dashboard';
import * as razorpay from '../lib/razorpay';
import { ChoosePlanStep } from './ChoosePlanStep';
import { DashboardPlanTab } from './DashboardPlanTab';

vi.mock('../api/billing');
vi.mock('../lib/razorpay');

const PRO_ONLY: Billing = { availablePlans: ['pro'], subscription: null };
const RUNNING: Billing = {
  availablePlans: ['pro'],
  subscription: { plan: 'pro', status: 'active', periodEnd: '2027-01-12T00:00:00Z', cancelAtPeriodEnd: false },
};

function renderTab(
  props: Partial<React.ComponentProps<typeof DashboardPlanTab>> = {}
) {
  const onBillingChange = vi.fn();
  render(
    <DashboardPlanTab
      theme="light"
      plan="free"
      email="asha@example.com"
      fullName="Asha Rao"
      billing={NO_BILLING}
      onBillingChange={onBillingChange}
      {...props}
    />
  );
  return { onBillingChange };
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

  it('offers only the plans that can be bought', () => {
    renderTab({ billing: PRO_ONLY });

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
        fullName=""
        billing={NO_BILLING}
        onBillingChange={vi.fn()}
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

  describe('paying', () => {
    beforeEach(() => {
      vi.mocked(billingApi.startSubscription).mockResolvedValue({ keyId: 'rzp_test', subscriptionId: 'sub_1' });
    });

    const openCheckoutPage = () => fireEvent.click(screen.getByRole('button', { name: 'Upgrade to Pro' }));

    it('opens the payment page of the plan chosen in onboarding, once', () => {
      const onCheckoutOpened = vi.fn();
      renderTab({ billing: PRO_ONLY, checkoutPlan: 'pro', onCheckoutOpened });
      expect(screen.getByRole('heading', { name: 'Fletchwisee Pro' })).toBeInTheDocument();
      expect(onCheckoutOpened).toHaveBeenCalledTimes(1);
    });

    it('shows the plans instead when the chosen plan cannot be bought', () => {
      renderTab({ billing: PRO_ONLY, checkoutPlan: 'premium', onCheckoutOpened: vi.fn() });
      expect(screen.queryByRole('heading', { name: 'Fletchwisee Premium' })).not.toBeInTheDocument();
      expect(screen.getByRole('article', { name: 'Pro plan' })).toBeInTheDocument();
    });

    it('switches to yearly prices and pays a yearly plan, with AutoPay', async () => {
      vi.mocked(razorpay.openCheckout).mockResolvedValue('closed');
      renderTab({
        billing: { availablePlans: ['pro', 'premium'], availableYearlyPlans: ['pro'], yearlyPriceMonths: 10, subscription: null },
      });
      expect(planCard('Pro').getByText('₹399')).toBeInTheDocument();

      fireEvent.click(screen.getByRole('button', { name: /^Yearly/ }));
      expect(screen.getByRole('button', { name: /^Yearly/ })).toHaveAttribute('aria-pressed', 'true');
      expect(planCard('Pro').getByText('₹3,990')).toBeInTheDocument();
      expect(planCard('Pro').getByText('₹332 a month · you save ₹798')).toBeInTheDocument();
      expect(planCard('Premium').getByText('Monthly only for now')).toBeInTheDocument();

      fireEvent.click(planCard('Pro').getByRole('button', { name: 'Upgrade to Pro, yearly' }));
      expect(screen.getByText(/AutoPay/)).toBeInTheDocument();
      fireEvent.click(screen.getByRole('button', { name: 'Pay ₹3,990 securely' }));
      await waitFor(() => expect(billingApi.startSubscription).toHaveBeenCalledWith('pro', 'yearly'));
    });

    it('shows our payment page with the price and the account, and can go back', () => {
      renderTab({ billing: PRO_ONLY });
      openCheckoutPage();

      expect(screen.getByRole('heading', { name: 'Fletchwisee Pro' })).toBeInTheDocument();
      expect(screen.getByText('asha@example.com')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: 'Pay ₹399 securely' })).toBeInTheDocument();

      fireEvent.click(screen.getByRole('button', { name: /back to plans/i }));
      expect(screen.getByRole('article', { name: 'Pro plan' })).toBeInTheDocument();
    });

    it('opens the payment window, and does not change the plan itself when it says "paid"', async () => {
      vi.mocked(razorpay.openCheckout).mockResolvedValue('paid');
      vi.spyOn(dashboardApi, 'getDashboard').mockResolvedValue(null); // the webhook has not arrived
      const { onBillingChange } = renderTab({ billing: PRO_ONLY });
      openCheckoutPage();

      fireEvent.click(screen.getByRole('button', { name: 'Pay ₹399 securely' }));

      await waitFor(() =>
        expect(razorpay.openCheckout).toHaveBeenCalledWith(
          expect.objectContaining({ keyId: 'rzp_test', subscriptionId: 'sub_1', email: 'asha@example.com' })
        )
      );
      expect(await screen.findByText('Confirming your payment...')).toBeInTheDocument();
      expect(onBillingChange).not.toHaveBeenCalled();
    });

    it('switches to the new plan once the API shows it', async () => {
      vi.mocked(razorpay.openCheckout).mockResolvedValue('paid');
      const dashboard = { user: { plan: 'pro' } } as Dashboard;
      vi.spyOn(dashboardApi, 'getDashboard').mockResolvedValue(dashboard);
      const { onBillingChange } = renderTab({ billing: PRO_ONLY });
      openCheckoutPage();

      fireEvent.click(screen.getByRole('button', { name: 'Pay ₹399 securely' }));

      expect(await screen.findByText('You are on Pro', undefined, { timeout: 5000 })).toBeInTheDocument();
      expect(onBillingChange).toHaveBeenCalledWith(dashboard);
    });

    it('stays on the page when the window is closed, and shows why a payment failed', async () => {
      vi.mocked(razorpay.openCheckout).mockResolvedValueOnce('closed');
      renderTab({ billing: PRO_ONLY });
      openCheckoutPage();
      fireEvent.click(screen.getByRole('button', { name: 'Pay ₹399 securely' }));
      expect(await screen.findByRole('button', { name: 'Pay ₹399 securely' })).toBeEnabled();

      vi.mocked(razorpay.openCheckout).mockRejectedValueOnce(new Error('Your bank declined the payment.'));
      fireEvent.click(screen.getByRole('button', { name: 'Pay ₹399 securely' }));

      expect(await screen.findByRole('alert')).toHaveTextContent('Your bank declined the payment.');
    });

    it('shows the API\'s reason when the payment cannot start', async () => {
      vi.mocked(billingApi.startSubscription).mockRejectedValue(new Error('Payments are not set up yet.'));
      renderTab({ billing: PRO_ONLY });
      openCheckoutPage();

      fireEvent.click(screen.getByRole('button', { name: 'Pay ₹399 securely' }));

      expect(await screen.findByRole('alert')).toHaveTextContent('Payments are not set up yet.');
      expect(razorpay.openCheckout).not.toHaveBeenCalled();
    });
  });

  describe('a paid plan', () => {
    it('shows when it renews, and offers no second purchase', () => {
      renderTab({ plan: 'pro', billing: RUNNING });

      expect(screen.getByRole('status')).toHaveTextContent('Your Pro plan renews on');
      expect(screen.queryByRole('button', { name: /^Upgrade/ })).not.toBeInTheDocument();
    });

    it('cancels only after asking, and then says it will not renew', async () => {
      const ended: Billing = {
        availablePlans: ['pro'],
        subscription: { plan: 'pro', status: 'active', periodEnd: '2027-01-12T00:00:00Z', cancelAtPeriodEnd: true },
      };
      const dashboard = { user: { plan: 'pro' }, billing: ended } as Dashboard;
      vi.mocked(billingApi.cancelSubscription).mockResolvedValue(dashboard);
      const { onBillingChange } = renderTab({ plan: 'pro', billing: RUNNING });

      fireEvent.click(screen.getByRole('button', { name: 'Cancel plan' }));
      expect(billingApi.cancelSubscription).not.toHaveBeenCalled();
      fireEvent.click(screen.getByRole('button', { name: 'Yes, cancel' }));

      await waitFor(() => expect(onBillingChange).toHaveBeenCalledWith(dashboard));
    });

    it('can be kept after all, and shows an error when cancelling fails', async () => {
      vi.mocked(billingApi.cancelSubscription).mockRejectedValue(new Error('Could not cancel just now.'));
      renderTab({ plan: 'pro', billing: RUNNING });

      fireEvent.click(screen.getByRole('button', { name: 'Cancel plan' }));
      fireEvent.click(screen.getByRole('button', { name: 'Keep plan' }));
      expect(screen.getByRole('button', { name: 'Cancel plan' })).toBeInTheDocument();

      fireEvent.click(screen.getByRole('button', { name: 'Cancel plan' }));
      fireEvent.click(screen.getByRole('button', { name: 'Yes, cancel' }));
      expect(await screen.findByRole('alert')).toHaveTextContent('Could not cancel just now.');
    });

    it('says when the last payment failed and when the plan will end', () => {
      renderTab({
        plan: 'pro',
        billing: { ...RUNNING, subscription: { ...RUNNING.subscription!, status: 'past_due' } },
      });

      expect(screen.getByRole('status')).toHaveTextContent('Your last payment did not go through');
      fireEvent.click(screen.getByRole('button', { name: 'Cancel plan' }));
      expect(screen.getByText(/Your plan stays until/)).toBeInTheDocument();
    });

    it('lets an unpaid plan whose period is over be cancelled at once', () => {
      renderTab({
        plan: 'pro',
        billing: {
          ...RUNNING,
          subscription: { ...RUNNING.subscription!, status: 'past_due', periodEnd: '2020-01-12T00:00:00Z' },
        },
      });

      expect(screen.getByRole('status')).toHaveTextContent('plan ends soon unless it does');
      fireEvent.click(screen.getByRole('button', { name: 'Cancel plan' }));
      expect(screen.getByText('Your plan ends now, and nothing more is charged.')).toBeInTheDocument();
    });
  });
});
