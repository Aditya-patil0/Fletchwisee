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
    <AdminJobApis theme={theme} onNotify={onNotify}>
      <AdminProfileLimits theme={theme} onNotify={onNotify} />
    </AdminJobApis>
  );
}
