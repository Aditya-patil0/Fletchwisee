import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../api/auth';
import { downloadJson } from '../lib/download';
import { DashboardProfileTab } from './DashboardProfileTab';

vi.mock('../lib/download', () => ({ downloadJson: vi.fn() }));

function renderTab(account: CurrentUser | null = null) {
  const handlers = {
    onPasswordChange: vi.fn(),
    onDetailsChange: vi.fn(async () => true),
    onSelectTab: vi.fn(),
    onDeleteAccount: vi.fn(async () => {}),
  };
  render(
    <DashboardProfileTab
      theme="dark"
      account={account}
      profile={{
        fullName: 'Asha Rao',
        email: 'asha@example.com',
        countryIso: 'IN',
        phoneNumber: '9876543210',
        city: 'Pune, Maharashtra',
        isWhatsApp: true,
        linkedinUrl: '',
        photoDataUrl: null,
      }}
      roles={['Backend Engineer']}
      jobPreferences={{
        primaryRole: 'Backend Engineer',
        secondaryRole: '',
        workModes: ['Hybrid'],
        preferredLocations: ['Pune, Maharashtra'],
      }}
      skillsCompanies={{
        skills: ['React', 'Docker', 'SQL'],
        experience: '1–3 yrs',
        companyTypes: ['gcc', 'product'],
        dreamCompanies: [],
        qualification: 'B.Tech / B.E.',
        resume: null,
      }}
      plan="free"
      alertsEnabled={false}
      {...handlers}
    />
  );
  return handlers;
}

const openCard = (name: RegExp) => fireEvent.click(screen.getByRole('button', { name }));

describe('DashboardProfileTab', () => {
  beforeEach(() => vi.clearAllMocks());

  it('summarises the saved answers', () => {
    renderTab();
    expect(screen.getByRole('heading', { name: 'Asha Rao' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /^Personal details/ })).toHaveTextContent(
      '+91 9876543210 · Pune'
    );
    expect(screen.getByRole('button', { name: /^Work mode/ })).toHaveTextContent('Hybrid, Pune');
    expect(screen.getByRole('button', { name: /^Company types/ })).toHaveTextContent(
      'GCC, Product-based'
    );
    expect(screen.getByRole('button', { name: /^Dream companies/ })).toHaveTextContent('None added');
    expect(screen.getByRole('button', { name: /^Alerts/ })).toHaveTextContent('Paused');
  });

  it('saves valid personal details, with the same checks as onboarding', async () => {
    const { onDetailsChange } = renderTab();
    openCard(/^Personal details/);
    const dialog = screen.getByRole('dialog', { name: 'Edit personal details' });

    fireEvent.change(within(dialog).getByLabelText('Mobile number'), { target: { value: '1' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(within(dialog).getByText('Enter a valid mobile number.')).toBeInTheDocument();
    expect(onDetailsChange).not.toHaveBeenCalled();

    fireEvent.change(within(dialog).getByLabelText('Mobile number'), {
      target: { value: '9000000000' },
    });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(onDetailsChange).toHaveBeenCalledWith({
      profile: expect.objectContaining({ fullName: 'Asha Rao', phoneNumber: '9000000000' }),
    });
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('stays open, with the edits, when saving fails', async () => {
    const { onDetailsChange } = renderTab();
    onDetailsChange.mockResolvedValue(false);
    openCard(/^Personal details/);
    const dialog = screen.getByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Full name'), { target: { value: 'Asha Iyer' } });
    const save = within(dialog).getByRole('button', { name: 'Save' });
    fireEvent.click(save);
    expect(save.closest('[aria-busy]')).toHaveAttribute('aria-busy', 'true');
    await waitFor(() => expect(save.closest('[aria-busy]')).toHaveAttribute('aria-busy', 'false'));
    expect(within(dialog).getByLabelText('Full name')).toHaveValue('Asha Iyer');
  });

  it('drops the edits on cancel, but not on Escape', () => {
    const { onDetailsChange } = renderTab();
    openCard(/^Work mode/);
    const dialog = screen.getByRole('dialog', { name: 'Edit job preferences' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Remote' }));

    fireEvent.keyDown(document, { key: 'Escape' });
    expect(dialog).toBeInTheDocument();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(onDetailsChange).not.toHaveBeenCalled();

    // Opening it again starts from the saved answers.
    openCard(/^Roles/);
    expect(screen.getByRole('button', { name: 'Remote' })).toHaveAttribute('aria-pressed', 'false');
  });

  it('edits skills and companies', async () => {
    const { onDetailsChange } = renderTab();
    openCard(/^Dream companies/);
    const dialog = screen.getByRole('dialog', { name: 'Edit skills and companies' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Startup' }));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save' }));
    expect(onDetailsChange).toHaveBeenCalledWith({
      skillsCompanies: expect.objectContaining({ companyTypes: ['gcc', 'product', 'startup'] }),
    });
    await waitFor(() => expect(dialog).not.toBeInTheDocument());
  });

  it('opens the tabs that own the resume, alerts and plan', () => {
    vi.stubEnv('VITE_RESUME_ENABLED', 'true');
    const { onSelectTab } = renderTab();
    openCard(/^Resume/);
    openCard(/^Alerts/);
    openCard(/^Plan/);
    expect(onSelectTab.mock.calls).toEqual([['resume'], ['alerts'], ['plan']]);
  });

  it('downloads the user data', () => {
    renderTab();
    openCard(/^Download my data/);
    expect(downloadJson).toHaveBeenCalledWith(
      'fletchwise-data.json',
      expect.objectContaining({
        profile: expect.objectContaining({ email: 'asha@example.com' }),
        plan: 'free',
        alertsEnabled: false,
      })
    );
  });

  it('deletes the account only after confirmation', async () => {
    const { onDeleteAccount } = renderTab();
    openCard(/^Delete account/);
    fireEvent.keyDown(document, { key: 'Escape' });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(onDeleteAccount).not.toHaveBeenCalled();

    openCard(/^Delete account/);
    const dialog = screen.getByRole('dialog', { name: 'Delete your account?' });
    expect(within(dialog).getByRole('button', { name: 'Cancel' })).toHaveFocus();
    const confirm = within(dialog).getByRole('button', { name: 'Delete account' });
    fireEvent.click(confirm);
    expect(onDeleteAccount).toHaveBeenCalled();
    // Still here only if it failed, and then it can be tried again.
    expect(confirm).toBeDisabled();
    await waitFor(() => expect(confirm).toBeEnabled());
  });

  it('changes the password with the current one', async () => {
    const account: CurrentUser = {
      id: '1', email: 'asha@example.com', fullName: 'Asha Rao', avatarUrl: null, plan: 'free',
      role: 'user', onboardingCompleted: true, username: 'asha', hasPassword: true,
    };
    const fetchMock = vi.fn(async (url: string, init: RequestInit) => {
      void [url, init];
      return Response.json(account);
    });
    vi.stubGlobal('fetch', fetchMock);
    const { onPasswordChange } = renderTab(account);
    openCard(/^Password Set · asha/);
    const dialog = screen.getByRole('dialog', { name: 'Change your password' });
    expect(within(dialog).queryByLabelText('Username')).not.toBeInTheDocument();
    fireEvent.change(within(dialog).getByLabelText('Current password'), { target: { value: 'Old-Pass-1' } });
    fireEvent.change(within(dialog).getByLabelText('New password'), { target: { value: 'New-Pass-2' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Save password' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(onPasswordChange).toHaveBeenCalledWith(account);
    expect(fetchMock.mock.calls[0][0]).toBe('/api/me/password');
    expect(JSON.parse(fetchMock.mock.calls[0][1].body as string)).toMatchObject({
      currentPassword: 'Old-Pass-1',
      newPassword: 'New-Pass-2',
    });
    vi.unstubAllGlobals();
  });

  it('emails a link to set the first password', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(Response.json({ title: 'We could not send the email.' }, { status: 503 }))
      .mockResolvedValue(new Response(null, { status: 202 }));
    vi.stubGlobal('fetch', fetchMock);
    renderTab({
      id: '1', email: 'asha@example.com', fullName: 'Asha Rao', avatarUrl: null, plan: 'free',
      role: 'user', onboardingCompleted: true, username: null, hasPassword: false,
    });
    openCard(/^Password Not set/);
    const dialog = screen.getByRole('dialog', { name: 'Set a password' });
    expect(within(dialog).queryByLabelText('Password')).not.toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Email me a link' }));
    expect(await within(dialog).findByRole('alert')).toHaveTextContent('We could not send the email.');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Email me a link' }));

    expect(await within(dialog).findByText(/A link is on its way to asha@example.com/)).toBeInTheDocument();
    expect(fetchMock).toHaveBeenLastCalledWith(
      '/api/auth/password/link',
      expect.objectContaining({ body: '{"email":"asha@example.com"}' })
    );
    fireEvent.click(within(dialog).getByRole('button', { name: 'Close' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    vi.unstubAllGlobals();
  });
});
