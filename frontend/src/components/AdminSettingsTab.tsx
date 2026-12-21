import type { Theme } from '../lib/theme';
import { AdminJobApis } from './AdminJobApis';
import { AdminProfileLimits } from './AdminProfileLimits';

interface AdminSettingsTabProps {
  theme: Theme;
  onNotify: (message: string) => void;
}

/** What admins can change about how the app works: the job search APIs and the limits of the profile. */
export function AdminSettingsTab({ theme, onNotify }: AdminSettingsTabProps) {
  return (
    <>
      <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">Settings</h1>
      <AdminJobApis theme={theme} onNotify={onNotify} />
      <AdminProfileLimits theme={theme} onNotify={onNotify} />
    </>
  );
}
