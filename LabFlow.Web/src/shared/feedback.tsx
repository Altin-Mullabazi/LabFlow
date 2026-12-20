import type { ReactNode } from 'react'
import { AlertIcon, CheckIcon, InboxIcon, InfoIcon } from './icons'

const alertIcons = { error: AlertIcon, info: InfoIcon, success: CheckIcon }

/** A message box. Errors get role="alert", the others role="status"; the icon is decorative. */
export function Alert({ kind, children }: { kind: 'error' | 'info' | 'success'; children: ReactNode }) {
  const Icon = alertIcons[kind]
  return (
    <div className={`alert alert-${kind}`}>
      <Icon />
      <p role={kind === 'error' ? 'alert' : 'status'}>{children}</p>
    </div>
  )
}

/** Placeholder rows while data loads, with a status text for screen readers. */
export function LoadingRows({ label, count = 3, className = 'skeleton-row' }: { label: string; count?: number; className?: string }) {
  return (
    <div className="stack stack-sm">
      <p role="status" className="visually-hidden">
        {label}
      </p>
      {Array.from({ length: count }, (_, i) => (
        <span key={i} className={`skeleton ${className}`} aria-hidden="true" />
      ))}
    </div>
  )
}

/** A large, quiet notice for a list without items. */
export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="empty-state">
      <InboxIcon />
      <p className="empty-state-title" role="status">
        {title}
      </p>
      {children}
    </div>
  )
}
