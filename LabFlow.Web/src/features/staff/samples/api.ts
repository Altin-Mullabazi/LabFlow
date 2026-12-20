import { staffRequest } from '../api'
import type {
  AnalysisTypeDetail,
  PatientInfo,
  ProcessSummary,
  RequestDetail,
  RequestSummary,
  SampleDetail,
  TechnicianItem,
} from './types'

/** The calls of the sample screens, all with the token of the staff session (staffRequest). */

export function registerSample(patientId: number, sampleType: string, collectionDate: string): Promise<{ sampleId: number }> {
  return staffRequest('/api/samples', { method: 'POST', body: { patientId, sampleType, collectionDate } })
}

export function findSampleByBarcode(barcode: string, signal?: AbortSignal): Promise<SampleDetail> {
  return staffRequest(`/api/samples/by-barcode/${encodeURIComponent(barcode)}`, { signal })
}

export function getSample(id: number, signal?: AbortSignal): Promise<SampleDetail> {
  return staffRequest(`/api/samples/${id}`, { signal })
}

export function getSampleProcesses(id: number, signal?: AbortSignal): Promise<ProcessSummary[]> {
  return staffRequest(`/api/samples/${id}/processes`, { signal })
}

export function receiveSample(id: number): Promise<void> {
  return staffRequest(`/api/samples/${id}/receive`, { method: 'POST' })
}

export function completeSample(id: number): Promise<void> {
  return staffRequest(`/api/samples/${id}/complete`, { method: 'POST' })
}

export function cancelSample(id: number): Promise<void> {
  return staffRequest(`/api/samples/${id}/cancel`, { method: 'POST' })
}

export function assignAnalysis(sampleId: number, requestedAnalysisId: number, employeeId: number): Promise<{ processId: number }> {
  return staffRequest('/api/analysis-processes', { method: 'POST', body: { sampleId, requestedAnalysisId, employeeId } })
}

export function cancelProcess(processId: number): Promise<void> {
  return staffRequest(`/api/analysis-processes/${processId}/cancel`, { method: 'POST' })
}

export function listTechnicians(signal?: AbortSignal): Promise<TechnicianItem[]> {
  return staffRequest('/api/employees/technicians', { signal })
}

/** The open requests of a patient, at most the API's maximum page size (100). */
export function listOpenRequests(patientId: number, signal?: AbortSignal): Promise<RequestSummary[]> {
  return staffRequest(`/api/patients/${patientId}/requests?onlyOpen=true&pageSize=100`, { signal })
}

export function getRequest(id: number, signal?: AbortSignal): Promise<RequestDetail> {
  return staffRequest(`/api/requests/${id}`, { signal })
}

/** POST /api/patients/search: the personal number goes in the body, never in the URL. */
export function findPatient(personalNumber: string, signal?: AbortSignal): Promise<PatientInfo> {
  return staffRequest('/api/patients/search', { method: 'POST', body: { personalNumber }, signal })
}

export function listAnalysisTypes(signal?: AbortSignal): Promise<AnalysisTypeDetail[]> {
  return staffRequest('/api/analysis-types', { signal })
}
