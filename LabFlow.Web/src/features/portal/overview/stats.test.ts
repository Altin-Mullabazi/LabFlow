import { describe, expect, it } from 'vitest'
import { buildOverviewStats, mergeActivities, monthlyBuckets } from './stats'

describe('overview statistics', () => {
  it('excludes cancelled analyses from the completed percentage and retains unknown statuses', () => {
    const requests = [{ requestId: 1, requestDate: '2026-01-01T10:00:00Z', status: 'InProgress', analyses: [{ analysisTypeCode: 'A', analysisTypeName: 'A', status: 'Completed' }, { analysisTypeCode: 'B', analysisTypeName: 'B', status: 'Cancelled' }, { analysisTypeCode: 'C', analysisTypeName: 'C', status: 'NewStatus' }] }]
    const stats = buildOverviewStats(requests, [])
    expect(stats.completedPercent).toBe(50)
    expect(stats.statusCounts.find((item) => item.status === 'NewStatus')?.count).toBe(1)
  })
  it('builds six buckets across a year boundary and sorts activities', () => {
    const requests = [{ requestId: 2, requestDate: '2025-12-20T10:00:00Z', status: 'Registered', analyses: [] }, { requestId: 1, requestDate: '2026-01-20T10:00:00Z', status: 'Registered', analyses: [] }]
    expect(monthlyBuckets(requests, new Date(2026, 1, 4)).map((bucket) => bucket.count)).toEqual([0, 0, 0, 1, 1, 0])
    expect(mergeActivities(requests, []).map((item) => item.id)).toEqual([1, 2])
  })
})
