import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { DashboardResumeTab } from './DashboardResumeTab';
import type { ResumeFileData } from './SkillsCompaniesStep';

const SAVED_RESUME: ResumeFileData = {
  name: 'asha-cv.pdf',
  sizeBytes: 2048,
  uploadedAt: '2026-01-01T00:00:00.000Z',
  mimeType: 'application/pdf',
};

function renderTab(resume: ResumeFileData | null) {
  const onResumeChange = vi.fn();
  render(
    <DashboardResumeTab
      theme="dark"
      skillsCompanies={{
        skills: ['React', 'Docker', 'SQL'],
        experience: '1–3 yrs',
        companyTypes: ['gcc', 'product'],
        dreamCompanies: [],
        qualification: 'B.Tech / B.E.',
        resume,
      }}
      onResumeChange={onResumeChange}
    />
  );
  return onResumeChange;
}

function chooseFile(name: string) {
  fireEvent.change(screen.getByLabelText('Resume file'), {
    target: { files: [new File(['cv'], name)] },
  });
}

describe('DashboardResumeTab', () => {
  it('adds a resume', () => {
    const onResumeChange = renderTab(null);
    expect(screen.getByRole('button', { name: 'Upload resume' })).toBeInTheDocument();
    chooseFile('cv.docx');
    expect(onResumeChange).toHaveBeenCalledWith(expect.objectContaining({ name: 'cv.docx' }));
  });

  it('keeps the saved resume when the new file has the wrong type', () => {
    const onResumeChange = renderTab(SAVED_RESUME);
    chooseFile('cv.exe');
    expect(screen.getByRole('alert')).toHaveTextContent('Upload a PDF, DOC, or DOCX file.');
    expect(onResumeChange).not.toHaveBeenCalled();
    expect(screen.getByText('asha-cv.pdf')).toBeInTheDocument();
  });

  it('removes the resume', () => {
    const onResumeChange = renderTab(SAVED_RESUME);
    expect(screen.getByText('2 KB')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Remove resume' }));
    expect(onResumeChange).toHaveBeenCalledWith(null);
  });

  it('shows tailoring as coming soon', () => {
    renderTab(SAVED_RESUME);
    expect(screen.getByRole('heading', { name: 'Resume tailoring' })).toBeInTheDocument();
    expect(screen.getByText('Coming soon')).toBeInTheDocument();
  });
});
