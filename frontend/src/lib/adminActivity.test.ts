import { describe, expect, it } from 'vitest'
import { describeActivity } from './adminActivity'

const entry = { id: 1, at: '2026-12-14T06:00:00Z', actorUserId: null, actor: 'Asha', entityId: 'x' }

describe('describeActivity', () => {
  it('describes the repair actions', () => {
    expect(describeActivity({ ...entry, action: 'fetch.run', entityType: 'fetch', entityName: 'morning fetch' })).toBe(
      'Ran the morning fetch again'
    )
    expect(
      describeActivity({
        ...entry,
        action: 'email.resend',
        entityType: 'user',
        entityName: 'Ravi Kumar',
        before: null,
        after: { name: 'Ravi Kumar', slot: 'morning' },
      })
    ).toBe('Sent Ravi Kumar the morning email again')
  })

  it('describes changes of the job search APIs', () => {
    const api = { ...entry, entityType: 'job_api', entityId: 'adzuna', entityName: 'Adzuna', action: 'job-api.update' }
    const change = (before: object, after: object) => describeActivity({ ...api, before, after } as never)
    expect(change({ isEnabled: true }, { isEnabled: false })).toBe('Switched the job API Adzuna off')
    expect(change({ isEnabled: true, apiKey: 'not set' }, { isEnabled: true, apiKey: 'changed' })).toBe('Changed the job API Adzuna')
    expect(describeActivity({ ...api, action: 'job-api.view-keys' })).toBe('Viewed the keys of the job APIs')
    expect(describeActivity({ ...api, action: 'job-search.update' })).toBe('Changed what the job APIs search for')
  })

  it('describes a change of the profile limits', () => {
    expect(describeActivity({ ...entry, action: 'limits.update', entityType: 'limits', entityId: 'profile', entityName: null })).toBe(
      'Changed the profile limits'
    )
  })

  it('falls back to the action and id for anything unknown', () => {
    expect(describeActivity({ ...entry, action: 'plan.export', entityType: 'plan', entityName: null })).toBe(
      'plan.export: plan x'
    )
  })
})
