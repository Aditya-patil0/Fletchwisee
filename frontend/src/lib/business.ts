/**
 * The business behind Fletchwisee, shown on the contact and policy pages. Set at build time from `.env`
 * (`Business__Name`, `Business__Email`, `Business__Phone`, `Business__Address`, passed in by docker-compose).
 * A value that is not set is left out of the pages; Razorpay expects all four before it allows live payments.
 */
export interface BusinessDetails {
  /** The legal name of the seller, as registered with Razorpay. */
  name: string;
  email: string;
  phone: string;
  address: string;
}

export function getBusinessDetails(): BusinessDetails {
  const read = (value: string | undefined) => (value ?? '').trim();
  return {
    name: read(import.meta.env.VITE_BUSINESS_NAME) || 'Fletchwisee',
    email: read(import.meta.env.VITE_BUSINESS_EMAIL),
    phone: read(import.meta.env.VITE_BUSINESS_PHONE),
    address: read(import.meta.env.VITE_BUSINESS_ADDRESS),
  };
}
