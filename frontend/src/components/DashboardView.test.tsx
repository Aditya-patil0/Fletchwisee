import { fireEvent, render, screen, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { DashboardView } from './DashboardView';

function renderDashboard() {
  const handlers = {
    onToggleTheme: vi.fn(),
    onResumeChange: vi.fn(),
    onAlertsEnabledChange: vi.fn(),
    onDetailsChange: vi.fn(),
    onDeleteData: vi.fn(),
    onLogout: vi.fn(),
    onNotify: vi.fn(),
  };
  render(
    <DashboardView
      theme="dark"
      account={null}
      onAccountChange={vi.fn()}
      profile={{
        fullName: 'Asha Rao',
        email: 'asha@example.com',
        countryIso: 'IN',
        phoneNumber: '9876543210',
        city: 'Pune',
        isWhatsApp: true,
        linkedinUrl: '',
        photoDataUrl: null,
      }}
      jobPreferences={{
        primaryRole: 'Backend Developer',
        secondaryRole: '',
        workModes: ['Remote'],
        preferredLocations: [],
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
      alertsEnabled
      {...handlers}
    />
  );
  return handlers;
}

// jsdom shows both the desktop and the mobile navigation; use the desktop one.
function openTab(name: RegExp) {
  const nav = screen.getAllByRole('navigation', { name: 'Dashboard navigation' })[0];
  fireEvent.click(within(nav).getByRole('button', { name }));
}

const card = (name: RegExp) => screen.getByRole('article', { name });

describe('DashboardView', () => {
  it('greets the user and shows the first six jobs, marked as samples', () => {
    renderDashboard();

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Asha – 12 jobs matched');
    expect(screen.getByText('Sample jobs')).toBeInTheDocument();
    expect(screen.getAllByRole('article')).toHaveLength(6);
  });

  it('scores the profile from the onboarding answers', () => {
    vi.stubEnv('VITE_RESUME_ENABLED', 'true');
    renderDashboard();

    // 45 base + name 8 + phone 7 + city 5 + role 5 + three skills 5
    expect(screen.getByText('75%')).toBeInTheDocument();
    expect(screen.getByText('Your resume is missing')).toBeInTheDocument();
  });

  it('leaves the resume out when it is switched off', () => {
    window.history.replaceState(null, '', '/dashboard/resume');
    renderDashboard();

    // The address opens Home. The same answers as above, out of 85 instead of 100.
    expect(screen.getByText('88%')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Complete profile' })).toBeInTheDocument();
    expect(screen.queryByText(/resume/i)).not.toBeInTheDocument();

    for (const tab of [/^Plan/, /^Profile/]) {
      openTab(tab);
      expect(screen.queryByText(/resume/i)).not.toBeInTheDocument();
    }
  });

  it('combines filters, and clears them', () => {
    renderDashboard();
    openTab(/^Jobs/);
    expect(screen.getByText('Showing 12 of 12 jobs')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'FAANG' }));
    expect(screen.getByText('Showing 2 of 12 jobs')).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Filter by location'), {
      target: { value: 'Bengaluru' },
    });
    expect(screen.getAllByRole('article')).toHaveLength(1);
    expect(card(/Google/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Clear filters' }));
    expect(screen.getAllByRole('article')).toHaveLength(12);
  });

  it('offers a reset when nothing matches', () => {
    renderDashboard();
    fireEvent.change(screen.getByLabelText('Search jobs'), { target: { value: 'zzzz' } });
    expect(screen.getByText('No jobs match these filters')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Reset filters' }));
    expect(screen.getAllByRole('article')).toHaveLength(6);
  });

  it('keeps saved and applied jobs in their own lists', () => {
    const { onNotify } = renderDashboard();
    fireEvent.click(within(card(/CloudScale/)).getByRole('button', { name: 'Save job' }));
    fireEvent.click(within(card(/TechVantage/)).getByRole('button', { name: 'Mark applied' }));
    expect(onNotify).toHaveBeenCalledWith('Senior Full Stack Engineer marked as applied.');

    openTab(/^Saved/);
    expect(screen.getAllByRole('article')).toHaveLength(1);
    expect(card(/CloudScale/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Applied (1)' }));
    expect(card(/TechVantage/)).toBeInTheDocument();

    // Clicking again takes the mark off.
    fireEvent.click(within(card(/TechVantage/)).getByRole('button', { name: 'Applied' }));
    expect(screen.getByText('No applied jobs yet')).toBeInTheDocument();
  });

  it('shows search results in the jobs tab when searching from the saved tab', () => {
    renderDashboard();
    openTab(/^Saved/);
    expect(screen.getByText('No saved jobs yet')).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Search jobs'), { target: { value: 'netflix' } });
    expect(screen.getByText('Showing 1 of 12 jobs')).toBeInTheDocument();
  });

  it('opens the job details and returns focus when closed with Escape', () => {
    renderDashboard();
    const title = within(card(/CloudScale/)).getByRole('button', { name: 'Backend Developer' });
    title.focus();
    fireEvent.click(title);

    const dialog = screen.getByRole('dialog', { name: 'Backend Developer' });
    const close = within(dialog).getByRole('button', { name: 'Close job details' });
    expect(close).toHaveFocus();

    // Tab wraps around inside the dialog.
    fireEvent.keyDown(close, { key: 'Tab', shiftKey: true });
    expect(within(dialog).getByRole('button', { name: 'Mark applied' })).toHaveFocus();

    fireEvent.keyDown(document, { key: 'Escape' });
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(title).toHaveFocus();
  });

  it('opens the resume, alerts and plan tabs, without the sample jobs label', () => {
    vi.stubEnv('VITE_RESUME_ENABLED', 'true');
    renderDashboard();
    fireEvent.click(screen.getByRole('button', { name: 'Add resume' }));
    expect(screen.getByRole('heading', { level: 1, name: 'Resume' })).toBeInTheDocument();
    expect(screen.queryByText('Sample jobs')).not.toBeInTheDocument();

    openTab(/^Alerts/);
    expect(screen.getByRole('switch', { name: 'Job alerts' })).toBeChecked();

    openTab(/^Plan/);
    expect(screen.getByText('Current plan')).toBeInTheDocument();

    openTab(/^Profile/);
    expect(screen.getByRole('button', { name: 'Download my data' })).toBeInTheDocument();

    // Searching from any of these tabs shows the results in the jobs tab.
    fireEvent.change(screen.getByLabelText('Search jobs'), { target: { value: 'netflix' } });
    expect(screen.getByText('Showing 1 of 12 jobs')).toBeInTheDocument();
  });

  it('switches theme and logs out', () => {
    const { onToggleTheme, onLogout } = renderDashboard();
    fireEvent.click(screen.getByRole('button', { name: 'Light mode' }));
    expect(onToggleTheme).toHaveBeenCalledWith('light');

    fireEvent.click(screen.getAllByRole('button', { name: 'Logout' })[0]);
    expect(onLogout).toHaveBeenCalled();
  });
});
