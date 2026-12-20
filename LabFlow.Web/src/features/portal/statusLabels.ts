/** Albanian labels and badge tones of the request and analysis statuses sent by the API. */

export type BadgeTone = 'success' | 'warning' | 'info' | 'danger' | 'neutral'

export interface StatusLabel {
  label: string
  tone: BadgeTone
}

const requestStatuses: Record<string, StatusLabel> = {
  Registered: { label: 'E regjistruar', tone: 'neutral' },
  InProgress: { label: 'Në procesim', tone: 'info' },
  Completed: { label: 'E përfunduar', tone: 'success' },
  Cancelled: { label: 'E anuluar', tone: 'danger' },
}

const analysisStatuses: Record<string, StatusLabel> = {
  Requested: { label: 'E kërkuar', tone: 'neutral' },
  SampleReceived: { label: 'Mostra u pranua', tone: 'info' },
  InProgress: { label: 'Në procesim', tone: 'info' },
  Completed: { label: 'E përfunduar', tone: 'success' },
  Cancelled: { label: 'E anuluar', tone: 'danger' },
}

/** An unknown status is shown as it came, so a new API value never breaks the page. */
const unknown = (status: string): StatusLabel => ({ label: status, tone: 'neutral' })

const lookup = (table: Record<string, StatusLabel>, status: string): StatusLabel =>
  Object.hasOwn(table, status) ? table[status] : unknown(status)

export const requestStatusLabel = (status: string): StatusLabel => lookup(requestStatuses, status)

export const analysisStatusLabel = (status: string): StatusLabel => lookup(analysisStatuses, status)

/** The four steps of an analysis that is not cancelled, in order. */
export const analysisSteps = ['Requested', 'SampleReceived', 'InProgress', 'Completed'] as const
