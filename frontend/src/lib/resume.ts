import type { ResumeFileData } from '../components/SkillsCompaniesStep';

const MAX_RESUME_BYTES = 5 * 1024 * 1024;

/**
 * Checks the file's name and size, and returns either its details or an error to show.
 * MOCK: the file itself is not kept or uploaded; see `ResumeFileData`.
 */
export function readResumeFile(file: File): { resume: ResumeFileData } | { error: string } {
  if (!/\.(pdf|doc|docx)$/i.test(file.name)) {
    return { error: 'Upload a PDF, DOC, or DOCX file.' };
  }
  if (file.size > MAX_RESUME_BYTES) return { error: 'File must be under 5 MB.' };
  return {
    resume: {
      name: file.name,
      sizeBytes: file.size,
      uploadedAt: new Date().toISOString(),
      mimeType: file.type || 'application/pdf',
    },
  };
}

export function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}
