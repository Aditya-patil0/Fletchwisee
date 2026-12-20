/**
 * Razorpay Checkout: loads Razorpay's script and opens its payment window. We do not draw the card or UPI form, so
 * no payment details pass through our page or our server.
 * https://razorpay.com/docs/payments/payment-gateway/web-integration/standard/
 */
interface CheckoutWindow {
  open(): void;
  on(event: 'payment.failed', handler: (response: { error: { description?: string } }) => void): void;
}

type CheckoutConstructor = new (options: Record<string, unknown>) => CheckoutWindow;

const SCRIPT_URL = 'https://checkout.razorpay.com/v1/checkout.js';
const BRAND_COLOR = '#5B45F5';

let loading: Promise<CheckoutConstructor> | null = null;

function loadCheckout(): Promise<CheckoutConstructor> {
  loading ??= new Promise((resolve, reject) => {
    const fail = () => {
      script.remove();
      loading = null; // allow another try
      reject(new Error('Could not load the payment window. Check your connection or ad blocker, then try again.'));
    };
    const script = document.createElement('script');
    script.src = SCRIPT_URL;
    script.async = true;
    script.onerror = fail;
    script.onload = () => {
      const checkout = (window as { Razorpay?: CheckoutConstructor }).Razorpay;
      if (checkout) resolve(checkout);
      else fail();
    };
    document.head.appendChild(script);
  });
  return loading;
}

interface CheckoutRequest {
  keyId: string;
  subscriptionId: string;
  description: string;
  email: string;
  fullName: string;
}

/**
 * Opens the payment window. Resolves "paid" when Razorpay says the payment went through, and "closed" when the user
 * closed the window. "Paid" only means the browser was told so: the plan changes when Razorpay's webhook reaches the API.
 */
export async function openCheckout(request: CheckoutRequest): Promise<'paid' | 'closed'> {
  const Checkout = await loadCheckout();
  return new Promise((resolve, reject) => {
    const window_ = new Checkout({
      key: request.keyId,
      subscription_id: request.subscriptionId,
      name: 'Fletchwisee',
      description: request.description,
      prefill: { name: request.fullName, email: request.email },
      theme: { color: BRAND_COLOR },
      handler: () => resolve('paid'),
      modal: { ondismiss: () => resolve('closed') },
    });
    window_.on('payment.failed', (response) =>
      reject(new Error(response.error.description || 'The payment did not go through. Please try again.'))
    );
    window_.open();
  });
}
