/** SampleDetail of the API. collectionDate is UTC; status is the name of the sample status. */
export interface SampleDetail {
  sampleId: number
  patientId: number
  sampleType: string
  collectionDate: string
  status: string
  barcode: string
}

/** ProcessSummary of GET /api/samples/{id}/processes; the analysis type is "?" when the Patient Portal does not know it. */
export interface ProcessSummary {
  processId: number
  requestedAnalysisId: number
  employeeId: number
  status: string
  isOpen: boolean
  resultId: number | null
  resultStatus: string | null
  analysisTypeCode: string
  analysisTypeName: string
}

export interface TechnicianItem {
  employeeId: number
  fullName: string
  specialization: string | null
}

/** PatientInfo of POST /api/patients/search. */
export interface PatientInfo {
  patientId: number
  personalNumber: string
  firstName: string
  lastName: string
  dateOfBirth: string
  gender: string
}

/** RequestSummary of GET /api/patients/{patientId}/requests. */
export interface RequestSummary {
  requestId: number
  requestDate: string
  status: string
  analyses: { requestedAnalysisId: number; status: string }[]
}

export interface RequestedAnalysisDetail {
  requestedAnalysisId: number
  code: string
  name: string
  requiredSampleType: string
  priority: string
  status: string
}

/** RequestDetail of GET /api/requests/{id}. */
export interface RequestDetail {
  requestId: number
  patientId: number
  requestDate: string
  status: string
  clinicalNotes: string
  analyses: RequestedAnalysisDetail[]
}

/** AnalysisTypeDetail of GET /api/analysis-types; only the sample type is used here. */
export interface AnalysisTypeDetail {
  analysisTypeId: number
  code: string
  name: string
  requiredSampleType: string
}

/** State given to the sample detail page by the pages that open it. */
export interface SampleLocationState {
  registered?: boolean
  patientName?: string
}
