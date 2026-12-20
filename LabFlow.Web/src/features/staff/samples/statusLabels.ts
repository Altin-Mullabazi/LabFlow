/** Albanian labels and badge classes of the statuses the sample screens show; an unknown status is shown as it is. */

interface StatusLabel {
  label: string
  badge: string
}

const sampleStatuses: Record<string, StatusLabel> = {
  Collected: { label: 'E mbledhur', badge: 'badge-neutral' },
  Received: { label: 'E pranuar', badge: 'badge-info' },
  Processing: { label: 'Në procesim', badge: 'badge-warning' },
  Completed: { label: 'E përfunduar', badge: 'badge-success' },
  Cancelled: { label: 'E anuluar', badge: 'badge-danger' },
}

const processStatuses: Record<string, StatusLabel> = {
  Assigned: { label: 'I caktuar', badge: 'badge-neutral' },
  Processing: { label: 'Në procesim', badge: 'badge-warning' },
  Completed: { label: 'I përfunduar', badge: 'badge-success' },
  Cancelled: { label: 'I anuluar', badge: 'badge-danger' },
}

const resultStatuses: Record<string, StatusLabel> = {
  Entered: { label: 'I regjistruar', badge: 'badge-info' },
  Validated: { label: 'I validuar', badge: 'badge-success' },
  Rejected: { label: 'I refuzuar', badge: 'badge-danger' },
}

const requestedAnalysisStatuses: Record<string, string> = {
  Requested: 'E kërkuar',
  SampleReceived: 'Mostra e pranuar',
  InProgress: 'Në proces',
  Completed: 'E përfunduar',
  Cancelled: 'E anuluar',
}

const priorities: Record<string, string> = {
  Routine: 'Rutinë',
  Urgent: 'Urgjente',
}

const unknown = (status: string): StatusLabel => ({ label: status, badge: 'badge-neutral' })

export const sampleStatus = (status: string): StatusLabel => sampleStatuses[status] ?? unknown(status)

export const processStatus = (status: string): StatusLabel => processStatuses[status] ?? unknown(status)

export const resultStatus = (status: string): StatusLabel => resultStatuses[status] ?? unknown(status)

export const requestedAnalysisStatusLabel = (status: string): string => requestedAnalysisStatuses[status] ?? status

export const priorityLabel = (priority: string): string => priorities[priority] ?? priority
