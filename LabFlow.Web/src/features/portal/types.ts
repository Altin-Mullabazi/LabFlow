/** Response of POST /api/portal/otp/verify. */
export interface AuthToken {
  accessToken: string
  expiresAtUtc: string
}

/** One issued report of GET /api/portal/reports. The API also sends requestId, resultIds and documentLocation; the UI never shows them. */
export interface ReportSummary {
  reportId: number
  reportNumber: string
  status: string
  issuedAt: string | null
}

export interface PortalReportResult {
  analysisTypeCode: string
  analysisTypeName: string
  value: string
  unit: string | null
  normalRange: string | null
  interpretation: string | null
}

/** Response of GET /api/portal/reports/{id}. */
export interface PortalReportDetail {
  reportId: number
  reportNumber: string
  issuedAt: string
  results: PortalReportResult[]
}

/** One analysis of a request in GET /api/portal/requests. */
export interface PortalRequestedAnalysis {
  analysisTypeCode: string
  analysisTypeName: string
  /** RequestedAnalysisStatus: Requested, SampleReceived, InProgress, Completed, Cancelled. */
  status: string
}

/** One request of GET /api/portal/requests, newest first. */
export interface PortalRequestSummary {
  requestId: number
  requestDate: string
  /** RequestStatus: Registered, InProgress, Completed, Cancelled. */
  status: string
  analyses: PortalRequestedAnalysis[]
}
