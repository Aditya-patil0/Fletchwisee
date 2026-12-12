import { SAMPLE_COMPANIES, SAMPLE_ROLES } from '../data/adminData';
import type { Theme } from '../lib/theme';
import { AdminInsightsTab } from './AdminInsightsTab';

interface AdminSampleTabsProps {
  theme: Theme;
  onNotify: (message: string) => void;
}

/**
 * Insights, the admin tab that has no API yet, on made-up data. AdminDashboardView loads this file in local
 * development only, so a production build contains neither the tab nor the sample data.
 */
export default function AdminSampleTabs({ theme, onNotify }: AdminSampleTabsProps) {
  const isLight = theme === 'light';
  return (
    <>
      <p
        className={`self-start rounded-full border px-3 py-1 text-[11.5px] font-semibold ${
          isLight
            ? 'border-[#F3D08A] bg-[#FEF3C7] text-[#92400E]'
            : 'border-[#FBBF24]/30 bg-[#422E14] text-[#FBBF24]'
        }`}
      >
        Sample data · local development only
      </p>
      <AdminInsightsTab
        theme={theme}
        companies={SAMPLE_COMPANIES}
        roles={SAMPLE_ROLES}
        onNotify={onNotify}
      />
    </>
  );
}
