import type React from 'react';
import { Moon, Sun, Sunrise } from 'lucide-react';
import type { AlertChannel, AlertSlot, AlertsPreferencesData } from '../components/AlertsStep';

/** What the Free plan includes: one morning email a day. */
export const FREE_PLAN_ALERTS: AlertsPreferencesData = {
  channels: ['email'],
  slots: ['morning'],
};

export const ALERT_CHANNELS: Array<{ id: AlertChannel; label: string }> = [
  { id: 'email', label: 'Email' },
  { id: 'whatsapp', label: 'WhatsApp' },
  { id: 'sms', label: 'SMS' },
];

export const ALERT_SLOTS: Array<{
  id: AlertSlot;
  label: string;
  time: string;
  icon: React.ComponentType<{ className?: string }>;
}> = [
  { id: 'morning', label: 'Morning', time: '7:30 AM', icon: Sun },
  { id: 'afternoon', label: 'Afternoon', time: '1:30 PM', icon: Sunrise },
  { id: 'evening', label: 'Evening', time: '6:30 PM', icon: Moon },
];
