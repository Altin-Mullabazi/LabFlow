import { describe, expect, it } from 'vitest'
import { pickCandidates } from './candidates'
import type { ProcessSummary, RequestedAnalysisDetail } from './types'

const analysis = (id: number, type: string, status: string): RequestedAnalysisDetail => ({
  requestedAnalysisId: id,
  code: `A${id}`,
  name: `Analysis ${id}`,
  requiredSampleType: type,
  priority: 'Routine',
  status,
})

const process = (requestedAnalysisId: number, isOpen: boolean): ProcessSummary => ({
  processId: requestedAnalysisId + 1000,
  requestedAnalysisId,
  employeeId: 20,
  status: isOpen ? 'Assigned' : 'Cancelled',
  isOpen,
  resultId: null,
  resultStatus: null,
  analysisTypeCode: 'X',
  analysisTypeName: 'X',
})

describe('pickCandidates', () => {
  it('keeps requested and sample-received analyses of the same sample type, ignoring case and spaces', () => {
    const picked = pickCandidates(
      [
        analysis(1, 'Blood', 'Requested'),
        analysis(2, ' blood ', 'SampleReceived'),
        analysis(3, 'Urine', 'Requested'),
        analysis(4, 'Blood', 'InProgress'),
        analysis(5, 'Blood', 'Completed'),
        analysis(6, 'Blood', 'Requested'),
      ],
      'BLOOD',
      [process(6, true), process(1, false)],
    )

    expect(picked.matching.map((a) => a.requestedAnalysisId)).toEqual([1, 2])
    expect(picked.otherType).toBe(1)
    expect(picked.alreadyAssigned).toBe(1)
  })
})
