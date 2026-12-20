import { staffRequest } from '../api'
import { pageSize } from './limits'
import type { PendingResultItem, WorklistItem } from './types'

/** The calls of the processing screens, all with the token of the staff session (staffRequest). */

export function getWorklist(employeeId: number, page: number, signal?: AbortSignal, size = pageSize): Promise<WorklistItem[]> {
  return staffRequest(`/api/employees/${employeeId}/worklist?page=${page}&pageSize=${size}`, { signal })
}

export function startProcess(processId: number): Promise<void> {
  return staffRequest(`/api/analysis-processes/${processId}/start`, { method: 'POST' })
}

export interface ResultInput {
  value: string
  unit: string | null
  normalRange: string | null
  interpretation: string | null
}

export function recordResult(processId: number, input: ResultInput): Promise<{ resultId: number }> {
  return staffRequest(`/api/analysis-processes/${processId}/result`, { method: 'POST', body: input })
}

export function getPendingValidation(page: number, signal?: AbortSignal, size = pageSize): Promise<PendingResultItem[]> {
  return staffRequest(`/api/results/pending-validation?page=${page}&pageSize=${size}`, { signal })
}

export function validateResult(resultId: number): Promise<void> {
  return staffRequest(`/api/results/${resultId}/validate`, { method: 'POST' })
}

export function rejectResult(resultId: number): Promise<void> {
  return staffRequest(`/api/results/${resultId}/reject`, { method: 'POST' })
}
