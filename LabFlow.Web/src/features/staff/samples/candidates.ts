import type { ProcessSummary, RequestedAnalysisDetail } from './types'

/** Statuses of a requested analysis that can still get a process. */
export const assignableStatuses = ['Requested', 'SampleReceived']

/** Sample statuses in which analyses can be assigned. */
export const assignableSampleStatuses = ['Received', 'Processing']

const sameType = (a: string, b: string) => a.trim().toLocaleLowerCase() === b.trim().toLocaleLowerCase()

export interface Candidates {
  /** Analyses of the open requests that this sample can serve. */
  matching: RequestedAnalysisDetail[]
  /** Open analyses that need another sample type. */
  otherType: number
  /** Matching analyses that already have an open process on this sample. */
  alreadyAssigned: number
}

/** Picks the analyses this sample can serve: status Requested/SampleReceived, the same sample type, no open process. */
export function pickCandidates(
  analyses: RequestedAnalysisDetail[],
  sampleType: string,
  processes: ProcessSummary[],
): Candidates {
  const open = new Set(processes.filter((p) => p.isOpen).map((p) => p.requestedAnalysisId))
  const assignable = analyses.filter((a) => assignableStatuses.includes(a.status))
  const ofType = assignable.filter((a) => sameType(a.requiredSampleType, sampleType))
  return {
    matching: ofType.filter((a) => !open.has(a.requestedAnalysisId)),
    otherType: assignable.length - ofType.length,
    alreadyAssigned: ofType.filter((a) => open.has(a.requestedAnalysisId)).length,
  }
}
