/** WorklistItem of GET /api/employees/{employeeId}/worklist, in the server's order (urgent first). */
export interface WorklistItem {
  processId: number
  sampleId: number
  requestedAnalysisId: number
  status: string
  priority: string
  analysisTypeCode: string
  analysisTypeName: string
}

/** PendingResultItem of GET /api/results/pending-validation. */
export interface PendingResultItem {
  resultId: number
  processId: number
  requestedAnalysisId: number
  value: string
  unit: string | null
  normalRange: string | null
  interpretation: string | null
  analysisTypeCode: string
  analysisTypeName: string
}

/** State given to the result page by the worklist, so it can name the analysis (there is no GET for a process). */
export interface ResultLocationState {
  analysisTypeCode?: string
  analysisTypeName?: string
  sampleId?: number
}

/** State given back to the worklist after an action. */
export interface WorklistLocationState {
  notice?: string
}
