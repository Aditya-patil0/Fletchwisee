import type { ReactNode } from 'react';
import { getBusinessDetails } from '../lib/business';
import { legalPath, LEGAL_PAGES, navigate, type LegalPageId } from '../lib/navigation';

/** When the policies below last changed. Update it with every change of their wording. */
const POLICIES_UPDATED = '14 December 2026';

const LEGAL_TITLES: Record<LegalPageId, string> = {
  terms: 'Terms of Service',
  privacy: 'Privacy Policy',
  refunds: 'Cancellation & Refund Policy',
  contact: 'Contact us',
};

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="mt-5">
      <h3 className="text-[15px] font-bold text-[#111318]">{title}</h3>
      <div className="mt-1.5 space-y-2">{children}</div>
    </section>
  );
}

/** A link to another policy page that stays in the app. */
function PageLink({ page }: { page: LegalPageId }) {
  return (
    <a
      href={legalPath(page)}
      onClick={(event) => {
        event.preventDefault();
        navigate(legalPath(page));
      }}
      className="font-semibold text-[#2563EB] underline-offset-2 hover:underline"
    >
      {LEGAL_TITLES[page]}
    </a>
  );
}

function ContactLines() {
  const { name, email, phone, address } = getBusinessDetails();
  return (
    <ul className="space-y-1">
      <li>
        <span className="font-semibold text-[#111318]">{name}</span>
      </li>
      {email && (
        <li>
          Email:{' '}
          <a href={`mailto:${email}`} className="font-semibold text-[#2563EB]">
            {email}
          </a>
        </li>
      )}
      {phone && <li>Phone: {phone}</li>}
      {address && <li>Address: {address}</li>}
    </ul>
  );
}

function Terms() {
  return (
    <>
      <Section title="The service">
        <p>
          Fletchwise sends you emails about newly posted jobs that match the roles, places and work
          modes you choose. Jobs come from public company job boards. We do not employ you, do not
          act for any employer, and cannot promise that you will get an interview or a job. Applying
          happens on the employer&apos;s own site.
        </p>
      </Section>
      <Section title="Your account">
        <p>
          You sign in with your Google or Apple account. Keep your details accurate, use the service only for
          your own job search, and do not try to disrupt it or read data that is not yours. We may
          disable an account that breaks these terms.
        </p>
      </Section>
      <Section title="Plans and payments">
        <p>
          Free costs nothing. Pro and Premium are monthly subscriptions in Indian Rupees, paid
          through Razorpay, and renew every month until you cancel. Prices and what each plan
          includes are shown on the Plan tab before you pay. See the <PageLink page="refunds" /> for
          cancelling and refunds.
        </p>
      </Section>
      <Section title="Emails">
        <p>
          You can pause alerts or unsubscribe at any time, from the dashboard or with the link in
          every email. We also send emails about your account and payments, such as receipts.
        </p>
      </Section>
      <Section title="Ending">
        <p>
          You can delete your account at any time from the Profile tab. This removes everything we
          hold about you, including our copy of your payments; Razorpay keeps its own records of
          them. Deleting your account also ends a paid plan at once, so nothing more is charged; the
          period already paid for is not refunded.
        </p>
      </Section>
      <Section title="Changes and law">
        <p>
          We may change these terms; the date below shows the latest version, and we will tell
          paying users by email about changes that affect them. These terms are governed by the laws
          of India.
        </p>
      </Section>
    </>
  );
}

function Privacy() {
  return (
    <>
      <Section title="What we collect">
        <p>
          Your name and email from Google or Apple sign-in. What you enter during setup: phone number (stored
          encrypted), city, LinkedIn address, photo, the roles, places, skills and companies you are
          looking for, and your alert times. Which jobs we sent you and which you saved or applied
          to. For payments, the payment and subscription records Razorpay sends us; we never see or
          store your card or bank details.
        </p>
      </Section>
      <Section title="How we use it">
        <p>
          To match jobs to you, send your alerts and receipts, run your plan, and keep the service
          safe. We do not sell your data or use it for advertising.
        </p>
      </Section>
      <Section title="Who else handles it">
        <p>
          Google and Apple (sign-in), Brevo (sending emails) and Razorpay (payments), each only for that
          purpose, and our hosting provider.
        </p>
      </Section>
      <Section title="Cookies">
        <p>
          One cookie keeps you signed in. It cannot be read by the page&apos;s scripts. We use no
          tracking or advertising cookies.
        </p>
      </Section>
      <Section title="Your choices">
        <p>
          You can change your details on the Profile tab, pause or stop emails at any time, and
          delete your account, which removes all your data from Fletchwise. For anything else, see{' '}
          <PageLink page="contact" />.
        </p>
      </Section>
    </>
  );
}

function Refunds() {
  return (
    <>
      <Section title="Cancelling">
        <p>
          You can cancel Pro or Premium at any time from the Plan tab. It stops the next renewal:
          your plan stays active until the end of the period you paid for, and then you move to
          Free. Nothing more is charged after you cancel.
        </p>
      </Section>
      <Section title="Refunds">
        <p>
          A monthly payment is not refunded once its period has started, also when you cancel during
          that period.
        </p>
        <p>
          A payment taken in error, such as a double charge, or a charge after you cancelled, is
          refunded in full to the way you paid, within 7 working days of you telling us. Write to us
          as shown on <PageLink page="contact" /> with the payment id from your receipt.
        </p>
      </Section>
      <Section title="Delivery">
        <p>
          Fletchwise is an online service; nothing is shipped. A paid plan starts as soon as
          Razorpay confirms the payment, usually within a minute, and your receipt is emailed to
          you.
        </p>
      </Section>
    </>
  );
}

function Contact() {
  return (
    <>
      <Section title="Get in touch">
        <p>
          For help with your account, alerts or a payment, write to us. We answer within 2 working
          days.
        </p>
        <ContactLines />
      </Section>
    </>
  );
}

const CONTENT: Record<LegalPageId, () => ReactNode> = {
  terms: Terms,
  privacy: Privacy,
  refunds: Refunds,
  contact: Contact,
};

/** One policy page, open to everyone at /legal/<page>, with links to the others. */
export function LegalPage({ page, onClose }: { page: LegalPageId; onClose: () => void }) {
  const Content = CONTENT[page];
  return (
    <article
      aria-labelledby="legal-heading"
      className="w-full max-w-[640px] rounded-[18px] bg-white px-7 pt-8 pb-7 text-left text-[14px] leading-relaxed text-[#4B5060] shadow-[0_24px_60px_-14px_rgba(6,2,18,0.65)] sm:px-9"
    >
      <nav aria-label="Policies" className="flex flex-wrap gap-x-3 gap-y-1 text-[12.5px]">
        {LEGAL_PAGES.map((id) =>
          id === page ? (
            <span key={id} aria-current="page" className="font-semibold text-[#111318]">
              {LEGAL_TITLES[id]}
            </span>
          ) : (
            <PageLink key={id} page={id} />
          )
        )}
      </nav>
      <h2
        id="legal-heading"
        className="mt-5 text-[26px] font-extrabold tracking-[-0.03em] text-[#111318]"
      >
        {LEGAL_TITLES[page]}
      </h2>
      <p className="mt-1 text-[12.5px] text-[#7B8294]">
        {getBusinessDetails().name} · Last updated {POLICIES_UPDATED}
      </p>
      <Content />
      {page !== 'contact' && (
        <Section title="Questions">
          <ContactLines />
        </Section>
      )}
      <button
        type="button"
        onClick={onClose}
        className="mt-7 h-11 w-full cursor-pointer rounded-[10px] bg-[#111318] text-[14px] font-semibold text-white hover:bg-[#2A2D35]"
      >
        Back to Fletchwise
      </button>
    </article>
  );
}
