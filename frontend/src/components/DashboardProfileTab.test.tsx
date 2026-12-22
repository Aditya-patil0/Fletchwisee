import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { downloadJson } from '../lib/download';
import { DashboardProfileTab } from './DashboardProfileTab';

vi.mock('../lib/download', () => ({ downloadJson: vi.fn() }));

function renderTab() {
  const handlers = {
    onDetailsChange: vi.fn(async () => true),
    onSelectTab: vi.fn(),
    onDeleteAccount: vi.fn(async () => {}),
  };
  render(
    <DashboardProfileTab
      theme="dark"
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
    expect(screen.getByText('Backend Engineer · 1–3 yrs')).toBeInTheDocument();
    expect(screen.getByText('+91 9876543210 (WhatsApp)')).toBeInTheDocument();
    const facts = (name: string) =>
      within(screen.getByRole('region', { name }))
        .getAllByRole('definition')
        .map((fact) => fact.textContent);
    expect(facts('Job preferences')).toEqual(['Backend Engineer', 'Hybrid', 'Pune']);
    expect(facts('Skills and companies')).toEqual([
      'ReactDockerSQL',
      'GCCProduct-based',
      'None added',
      'B.Tech / B.E.',
    ]);
    expect(screen.getByRole('button', { name: /^Alerts/ })).toHaveTextContent('Paused');
  });

  it('saves valid personal details, with the same checks as onboarding', async () => {
    const { onDetailsChange } = renderTab();
    openCard(/^Edit personal details/);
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
    openCard(/^Edit personal details/);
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
    openCard(/^Edit job preferences/);
    const dialog = screen.getByRole('dialog', { name: 'Edit job preferences' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Remote' }));

    fireEvent.keyDown(document, { key: 'Escape' });
    expect(dialog).toBeInTheDocument();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(onDetailsChange).not.toHaveBeenCalled();

    // Opening it again starts from the saved answers.
    openCard(/^Edit job preferences/);
    expect(screen.getByRole('button', { name: 'Remote' })).toHaveAttribute('aria-pressed', 'false');
  });

  it('edits skills and companies', async () => {
    const { onDetailsChange } = renderTab();
    openCard(/^Edit skills and companies/);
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
      'fletchwisee-data.json',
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

});
