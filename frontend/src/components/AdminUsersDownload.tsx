import { useState } from 'react';
import { Download, Loader2, Lock } from 'lucide-react';
import { EXPORT_GROUPS, exportUsers, type ExportGroup } from '../api/admin';
import { errorMessage } from '../api/client';
import { OTP } from '../api/otp';
import { getAdminStyles, type Theme } from '../lib/theme';
import { Dialog } from './Dialog';
import { useOtpGate } from './useOtpGate';

/** Saves a file the browser got, under its name. */
function save(file: Blob, name: string) {
  const url = URL.createObjectURL(file);
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1_000);
}

/**
 * "Download all users": choose the columns, confirm with the code emailed to the admin, get an Excel file. The
 * download is in Activity. Mobile numbers are personal data, so it is behind the code like the API keys.
 */
export function AdminUsersDownload({ theme, onNotify }: { theme: Theme; onNotify: (message: string) => void }) {
  const { button } = getAdminStyles(theme);
  const otp = useOtpGate();
  const [open, setOpen] = useState(false);
  const [groups, setGroups] = useState<ExportGroup[]>(EXPORT_GROUPS.map(({ id }) => id));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const toggle = (id: ExportGroup) =>
    setGroups((chosen) => (chosen.includes(id) ? chosen.filter((g) => g !== id) : [...chosen, id]));

  const download = async () => {
    setError(null);
    if (!(await otp.require(OTP.usersExport, 'Download all users'))) return;
    setBusy(true);
    try {
      const { file, name } = await exportUsers(groups);
      save(file, name);
      setOpen(false);
      onNotify('The users file is downloaded.');
    } catch (reason) {
      setError(errorMessage(reason));
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        className={`inline-flex h-9 cursor-pointer items-center gap-2 rounded-[10px] border px-3.5 text-[12.5px] font-semibold ${button}`}
      >
        <Download aria-hidden="true" className="h-4 w-4" />
        Download all users
      </button>
      {open && (
        <Dialog labelledBy="download-heading" onClose={() => setOpen(false)} className="max-w-[460px] p-6">
          <h2 id="download-heading" className="text-[17px] font-bold">
            Download all users
          </h2>
          <p className="mt-1 text-[13px] text-[#5E5878]">An Excel file with one row for each user. Name and email are always in.</p>
          <fieldset className="mt-4">
            <legend className="text-[12px] font-bold tracking-[0.05em] text-[#5E5878] uppercase">Columns</legend>
            <div className="mt-2 grid grid-cols-1 gap-1.5 sm:grid-cols-2">
              {EXPORT_GROUPS.map(({ id, label }) => (
                <label key={id} className="flex cursor-pointer items-center gap-2 text-[13px]">
                  <input
                    type="checkbox"
                    checked={groups.includes(id)}
                    onChange={() => toggle(id)}
                    className="h-4 w-4 accent-[#7C5CFF]"
                  />
                  {label}
                </label>
              ))}
            </div>
          </fieldset>
          <p className="mt-4 flex items-start gap-2 rounded-[10px] bg-[#F5F2FE] px-3 py-2.5 text-[12.5px] text-[#3B2A7A]">
            <Lock aria-hidden="true" className="mt-0.5 h-3.5 w-3.5 shrink-0" />
            It holds personal data. We email you a code first, and the download is listed in Activity.
          </p>
          {error && (
            <p role="alert" className="mt-3 text-[13px] font-medium text-[#DC2626]">
              {error}
            </p>
          )}
          <div className="mt-5 flex justify-end gap-2">
            <button
              type="button"
              onClick={() => setOpen(false)}
              className="h-9 cursor-pointer rounded-[9px] border border-[#D9D3F5] px-4 text-[13px] font-semibold"
            >
              Cancel
            </button>
            <button
              type="button"
              disabled={busy}
              onClick={() => void download()}
              className="inline-flex h-9 cursor-pointer items-center gap-2 rounded-[9px] bg-[#7C5CFF] px-4 text-[13px] font-semibold text-white hover:bg-[#6D4AF0] disabled:opacity-60"
            >
              {busy && <Loader2 aria-hidden="true" className="h-4 w-4 animate-spin" />}
              Download Excel
            </button>
          </div>
        </Dialog>
      )}
      {otp.dialog}
    </>
  );
}
