import type { ActivityChange, ActivityEntry } from '../api/admin';

/** What each audited action means. See AdminAudit and the Admin services in the API. */
const ACTIONS: Record<string, (name: string, change?: ActivityChange) => string> = {
  'company.create': (name) => `Added company ${name}`,
  'company.update': (name) => `Edited company ${name}`,
  'company.activate': (name) => `Activated company ${name}`,
  'company.deactivate': (name) => `Deactivated company ${name}`,
  'company.reset-failures': (name) => `Reset the failures of ${name}`,
  'company.delete': (name) => `Deleted company ${name}`,
  'role.create': (name) => `Added role ${name}`,
  'role.update': (name) => `Edited role ${name}`,
  'role.backfill': (name) => `Matched recent jobs to role ${name} again`,
  'role.delete': (name) => `Deleted role ${name}`,
  'user.plan': (name, change) =>
    `Changed the plan of ${name}${typeof change?.after?.plan === 'string' ? ` to ${change.after.plan}` : ''}`,
  'user.admin-grant': (name) => `Made ${name} an admin`,
  'user.admin-revoke': (name) => `Removed admin access from ${name}`,
  'user.disable': (name) => `Disabled ${name}`,
  'user.enable': (name) => `Enabled ${name}`,
  'users.export': (_, change) =>
    `Downloaded the users${typeof change?.after?.rows === 'number' ? ` (${change.after.rows} rows)` : ''}`,
  'limits.update': () => 'Changed the profile limits',
  'job-search.update': () => 'Changed what the job APIs search for',
  'job-api.update': (name, change) => {
    const [before, after] = [change?.before?.isEnabled, change?.after?.isEnabled];
    if (before === after) return `Changed the job API ${name}`;
    return `Switched the job API ${name} ${after ? 'on' : 'off'}`;
  },
  'job-api.view-keys': () => 'Viewed the keys of the job APIs',
  'fetch.run': (name) => `Ran the ${name} again`,
  'email.resend': (name, change) =>
    `Sent ${name} the ${typeof change?.after?.slot === 'string' ? `${change.after.slot} ` : ''}email again`,
};

/** "Edited company Stripe". Falls back to the raw action and id for anything unknown. */
export function describeActivity(entry: ActivityEntry | ActivityChange): string {
  const name = entry.entityName ?? `${entry.entityType} ${entry.entityId}`;
  const describe = ACTIONS[entry.action];
  return describe
    ? describe(name, 'after' in entry ? entry : undefined)
    : `${entry.action}: ${name}`;
}
