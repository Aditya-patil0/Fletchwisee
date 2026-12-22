import type React from 'react';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { useState } from 'react';
import { describe, expect, it, vi } from 'vitest';
import type { CurrentUser } from '../api/auth';
import { NO_BILLING } from '../api/dashboard';
import { SAMPLE_JOBS, type DashboardJob } from '../data/dashboardJobs';
import { DashboardView } from './DashboardView';

const JOB: DashboardJob = {
  id: '1',
  monogram: 'AC',
  title: 'Backend Engineer',
  company: 'Acme Cloud',
  city: 'Pune',
  postedAgo: '2h ago',
  category: 'Product-based',
  summary: 'Build APIs.',
  applyUrl: 'https://example.com/jobs/1',
  isMatch: true,
  isSaved: false,
  isApplied: false,
};

const ACCOUNT: CurrentUser = {
  id: '1', email: 'asha@example.com', fullName: 'Asha Rao', avatarUrl: null, plan: 'free',
  role: 'user', onboardingCompleted: true,
};

type Props = React.ComponentProps<typeof DashboardView>;

// The jobs and their marks live in the parent, so the tests need a small stateful one.
function Harness(props: Props) {
  const [jobs, setJobs] = useState(props.jobs);
  return (
    <DashboardView
      {...props}
      jobs={jobs}
      onJobMarksChange={({ id }, marks) =>
        setJobs((prev) => prev.map((job) => (job.id === id ? { ...job, ...marks } : job)))
      }
    />
  );
}

/** Without changes: a dashboard with the sample test jobs and no account. */
function renderDashboard(changes: Partial<Props> = {}) {
  const handlers = {
    onToggleTheme: vi.fn(),
    onResumeChange: vi.fn(),
    onAlertsEnabledChange: vi.fn(),
    onDetailsChange: vi.fn(),
    onDeleteAccount: vi.fn(),
    onJobMarksChange: vi.fn(),
    onLogout: vi.fn(),
    onNotify: vi.fn(),
  };
  render(
    <Harness
      theme="dark"
      account={null}
      roles={['Backend Engineer']}
      jobs={SAMPLE_JOBS}
      hasMoreJobs={false}
      recentAlerts={[]}
      billing={NO_BILLING}
      onBillingChange={vi.fn()}
      alertSlots={['morning']}
      isSaving={false}
      onAlertSlotsChange={vi.fn()}
      onSendAlertNow={vi.fn()}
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
      {...changes}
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
  it('greets the user with a thought for the day and shows the first four matches, with no sample label', () => {
    renderDashboard();

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(/, Asha$/);
    expect(screen.getByText(/^Thought for /)).toBeInTheDocument();
    expect(screen.queryByText(/jobs matched/)).not.toBeInTheDocument();
    expect(screen.queryByText('Sample jobs')).not.toBeInTheDocument();
    const top = screen.getByRole('region', { name: 'Top matches' });
    expect(within(top).getAllByRole('article')).toHaveLength(4);
    fireEvent.click(within(top).getByRole('button', { name: 'See all matches' }));
    expect(window.location.pathname).toBe('/dashboard/jobs');
  });

  it('filters the home page from the filter card', () => {
    renderDashboard();
    const filters = screen.getByRole('region', { name: 'Filter jobs' });
    fireEvent.change(within(filters).getByLabelText('Location'), { target: { value: 'Bengaluru' } });
    expect(card(/Google/)).toBeInTheDocument();
    for (const job of screen.getAllByRole('article')) expect(job).toHaveTextContent('Bengaluru');

    fireEvent.click(within(filters).getByRole('button', { name: 'Clear' }));
    expect(within(screen.getByRole('region', { name: 'Top matches' })).getAllByRole('article')).toHaveLength(4);
  });

  it('opens the other tabs, the theme switch and log out from the phone menu', () => {
    const handlers = renderDashboard()
    const phone = screen.getAllByRole('navigation', { name: 'Dashboard navigation' })[1]
    fireEvent.click(within(phone).getByRole('button', { name: 'More' }))
    const sheet = screen.getByRole('dialog', { name: 'More' })
    expect(within(sheet).getByRole('button', { name: 'Dark mode' })).toHaveAttribute('aria-pressed', 'true')
    fireEvent.click(within(sheet).getByRole('button', { name: 'Light mode' }))
    expect(handlers.onToggleTheme).toHaveBeenCalled()
    expect(within(sheet).getByRole('button', { name: 'Log out' })).toBeInTheDocument()

    fireEvent.click(within(sheet).getByRole('button', { name: /Profile/ }))
    expect(screen.queryByRole('dialog', { name: 'More' })).not.toBeInTheDocument()
    expect(within(phone).getByRole('button', { name: 'More' })).toHaveAttribute('aria-current', 'page')
  })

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
    expect(screen.getAllByRole('article')).toHaveLength(4);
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

  it('shows jobs from the API, without the parts it does not have', () => {
    window.history.replaceState(null, '', '/dashboard/jobs');
    renderDashboard({
      account: ACCOUNT,
      hasMoreJobs: true,
      jobs: [JOB, { ...JOB, id: '2', company: 'Old Saved', isMatch: false, isSaved: true }],
    });
    // A saved job that does not match any more shows in the saved list only.
    expect(screen.getByText('Showing 1 of 1+ jobs')).toBeInTheDocument();
    expect(screen.queryByText('Sample jobs')).not.toBeInTheDocument();
    expect(screen.queryByText(/% match/)).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Filter by experience')).not.toBeInTheDocument();
    expect(
      within(screen.getByRole('group', { name: 'Filter by category' }))
        .getAllByRole('button')
        .map((button) => button.textContent)
    ).toEqual(['All', 'Product-based']);

    fireEvent.click(within(card(/Acme/)).getByRole('button', { name: 'Backend Engineer' }));
    const link = screen.getByRole('link', { name: 'View and apply at Acme Cloud' });
    expect(link).toHaveAttribute('href', 'https://example.com/jobs/1');
    expect(link).toHaveAttribute('rel', 'noopener noreferrer');
    fireEvent.keyDown(document, { key: 'Escape' });

    openTab(/^Saved/);
    expect(card(/Old Saved/)).toBeInTheDocument();
  });

  it('names Adzuna with a link in the details of its jobs only', () => {
    window.history.replaceState(null, '', '/dashboard/jobs');
    renderDashboard({
      account: ACCOUNT,
      jobs: [JOB, { ...JOB, id: '2', company: 'Found Ltd', fromAdzuna: true }],
    });
    fireEvent.click(within(card(/Acme/)).getByRole('button', { name: 'Backend Engineer' }));
    expect(screen.queryByRole('link', { name: 'The Adzuna API' })).not.toBeInTheDocument();
    fireEvent.keyDown(document, { key: 'Escape' });

    fireEvent.click(within(card(/Found Ltd/)).getByRole('button', { name: 'Backend Engineer' }));
    expect(screen.getByRole('link', { name: 'The Adzuna API' })).toHaveAttribute(
      'href',
      'https://www.adzuna.com'
    );
  });

  it('shows the other open jobs below the matching ones, with a label on each card', async () => {
    window.history.replaceState(null, '', '/dashboard/jobs');
    const onLoadMore = vi.fn(async () => {});
    const other = { ...JOB, isMatch: false, isOther: true };
    renderDashboard({
      account: ACCOUNT,
      jobs: [
        JOB,
        { ...other, id: '2', title: 'Sales Lead', company: 'Beta', city: 'Mumbai' },
        { ...other, id: '3', title: 'Data Engineer', company: 'Gamma' },
      ],
      hasMoreOtherJobs: true,
      onLoadMore,
    });
    expect(screen.getByText('Showing 1 of 1 jobs')).toBeInTheDocument();
    const others = screen.getByRole('region', { name: 'Beyond your search' });
    expect(within(others).getAllByRole('article')).toHaveLength(2);
    expect(within(others).getByText(/Showing 2 of 2\+ other open jobs/)).toBeInTheDocument();
    expect(within(card(/Acme/)).getByText('Matches you')).toBeInTheDocument();
    expect(within(card(/Beta/)).getByText('Beyond your search')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Show more jobs' }));
    expect(onLoadMore).toHaveBeenCalledWith(false);
    expect(await screen.findByRole('button', { name: 'Show more jobs' })).toBeEnabled();
    expect(screen.queryByRole('button', { name: 'Show more matching jobs' })).not.toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Search jobs'), { target: { value: 'sales' } });
    expect(screen.getAllByRole('article')).toHaveLength(1);
    expect(card(/Beta/)).toBeInTheDocument();
  });

  it('shows other jobs on the home tab while nothing matches', () => {
    renderDashboard({
      account: ACCOUNT,
      jobs: Array.from({ length: 8 }, (_, i) => ({
        ...JOB, id: String(i), company: `Other ${i}`, isMatch: false, isOther: true,
      })),
    });
    expect(screen.getByText('No matching jobs yet')).toBeInTheDocument();
    const others = screen.getByRole('region', { name: 'Beyond your search' });
    expect(within(others).getAllByRole('article')).toHaveLength(3);
    fireEvent.click(within(others).getByRole('button', { name: 'See more in Jobs' }));
    expect(screen.getAllByRole('article')).toHaveLength(8);
  });

  it('explains an empty list', () => {
    renderDashboard({ account: ACCOUNT, jobs: [] });
    expect(screen.queryByRole('region', { name: 'Filter jobs' })).not.toBeInTheDocument();
    expect(screen.getByText('No matching jobs yet')).toBeInTheDocument();
    expect(screen.queryByRole('group', { name: 'Filter by category' })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Review preferences' }));
    expect(window.location.pathname).toBe('/dashboard/profile');
  });

  it('switches theme and logs out', () => {
    const { onToggleTheme, onLogout } = renderDashboard();
    fireEvent.click(screen.getByRole('button', { name: 'Light mode' }));
    expect(onToggleTheme).toHaveBeenCalledWith('light');

    fireEvent.click(screen.getAllByRole('button', { name: 'Logout' })[0]);
    expect(onLogout).toHaveBeenCalled();
  });
});
