import { useEffect, useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router'
import { ApiError } from '../../../../shared/api/client'
import { Alert, LoadingRows } from '../../../../shared/feedback'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { roleLabel, StaffRoles } from '../../roles'
import { isAbort, useStaffErrorHandler } from '../../samples/errors'
import {
  activateEmployee,
  canReopenAnalysis,
  changeRole,
  deactivateEmployee,
  getEmployee,
  setPermission,
  updateEmployee,
} from '../api'
import { employeeErrorMessage } from '../errors'
import type { EmployeeDetail } from '../types'

type Load = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'ready'; employee: EmployeeDetail }

/** One employee: edit the profile, change the role, grant the reopen permission, deactivate or activate. */
export function EmployeeDetailPage() {
  usePageTitle('Punonjësi')
  const id = Number(useParams().id)
  const handleError = useStaffErrorHandler()
  const [load, setLoad] = useState<Load>({ kind: 'loading' })
  const [version, setVersion] = useState(0)
  const [notice, setNotice] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    const controller = new AbortController()
    getEmployee(id, controller.signal)
      .then((employee) => setLoad({ kind: 'ready', employee }))
      .catch((e: unknown) => {
        if (isAbort(e)) return
        const message = e instanceof ApiError && e.status === 404 ? 'Punonjësi nuk u gjet.' : handleError(e)
        if (message !== null) setLoad({ kind: 'error', message })
      })
    return () => controller.abort()
  }, [id, version, handleError])

  async function run(action: () => Promise<void>, done: string, confirmText?: string): Promise<boolean> {
    if (confirmText && !window.confirm(confirmText)) return false
    setBusy(true)
    setError(null)
    setNotice(null)
    try {
      await action()
      setNotice(done)
      setVersion((v) => v + 1)
      return true
    } catch (e) {
      const message = employeeErrorMessage(e, handleError)
      if (message !== null) setError(message)
      return false
    } finally {
      setBusy(false)
    }
  }

  if (load.kind === 'loading') return <LoadingRows label="Duke ngarkuar punonjësin…" />
  if (load.kind === 'error') {
    return (
      <section className="stack">
        <Link to="/staff/employees">← Punonjësit</Link>
        <Alert kind="error">{load.message}</Alert>
      </section>
    )
  }

  const { employee } = load
  return (
    <section className="stack stack-lg">
      <header className="page-header">
        <Link to="/staff/employees">← Punonjësit</Link>
        <h1 className="page-title">{employee.fullName}</h1>
        <p className="page-subtitle">
          {roleLabel(employee.role)} ·{' '}
          <span className={employee.isActive ? 'badge badge-success' : 'badge badge-neutral'}>
            {employee.isActive ? 'Aktiv' : 'Joaktiv'}
          </span>
        </p>
      </header>

      {notice && <Alert kind="success">{notice}</Alert>}
      {error && <Alert kind="error">{error}</Alert>}

      <ProfileForm
        key={`${employee.employeeId}-${version}`}
        employee={employee}
        busy={busy}
        onSave={(profile) => run(() => updateEmployee(employee.employeeId, profile), 'Profili u ruajt.')}
      />

      <RoleForm
        key={`role-${employee.role}-${version}`}
        employee={employee}
        busy={busy}
        onChange={(role) =>
          run(
            () => changeRole(employee.employeeId, role),
            'Roli u ndryshua.',
            `Ta ndryshoj rolin e ${employee.fullName} në ${roleLabel(role)}? Lejet e ekraneve ndryshojnë menjëherë.`,
          )
        }
      />

      <section className="card stack" aria-labelledby="access-title">
        <h2 id="access-title" className="card-title">
          Leje dhe qasje
        </h2>
        <label className="cluster">
          <input
            type="checkbox"
            role="switch"
            checked={employee.canReopenAnalysis}
            disabled={busy}
            onChange={(e) => {
              const granted = e.target.checked
              void run(
                () => setPermission(employee.employeeId, canReopenAnalysis, granted),
                granted ? 'Leja u dha.' : 'Leja u hoq.',
                granted
                  ? `T'i jap ${employee.fullName} lejen për të rihapur analiza?`
                  : `T'ia heq ${employee.fullName} lejen për të rihapur analiza?`,
              )
            }}
          />
          Mund të rihapë analiza
        </label>
        <div>
          {employee.isActive ? (
            <button
              type="button"
              className="btn btn-danger"
              disabled={busy}
              onClick={() =>
                void run(
                  () => deactivateEmployee(employee.employeeId),
                  'Llogaria u çaktivizua.',
                  `Ta çaktivizoj llogarinë e ${employee.fullName}? Nuk do të mund të hyjë më derisa të aktivizohet përsëri; të dhënat dhe proceset e tij mbeten.`,
                )
              }
            >
              Çaktivizo
            </button>
          ) : (
            <button
              type="button"
              className="btn btn-primary"
              disabled={busy}
              onClick={() =>
                void run(
                  () => activateEmployee(employee.employeeId),
                  'Llogaria u aktivizua.',
                  `Ta aktivizoj llogarinë e ${employee.fullName}? Do të mund të hyjë përsëri.`,
                )
              }
            >
              Aktivizo
            </button>
          )}
        </div>
      </section>
    </section>
  )
}

function ProfileForm({
  employee,
  busy,
  onSave,
}: {
  employee: EmployeeDetail
  busy: boolean
  onSave: (profile: { fullName: string; email: string; specialization: string | null }) => Promise<boolean>
}) {
  const [fullName, setFullName] = useState(employee.fullName)
  const [email, setEmail] = useState(employee.email)
  const [specialization, setSpecialization] = useState(employee.specialization ?? '')

  function onSubmit(event: FormEvent) {
    event.preventDefault()
    void onSave({ fullName: fullName.trim(), email: email.trim(), specialization: specialization.trim() || null })
  }

  return (
    <form className="card stack" onSubmit={onSubmit} aria-labelledby="profile-title" noValidate>
      <h2 id="profile-title" className="card-title">
        Profili
      </h2>
      <div className="field">
        <label htmlFor="edit-full-name">Emri i plotë</label>
        <input id="edit-full-name" className="input" maxLength={200} value={fullName} onChange={(e) => setFullName(e.target.value)} />
      </div>
      <div className="field">
        <label htmlFor="edit-email">Email</label>
        <input id="edit-email" className="input" type="email" maxLength={256} value={email} onChange={(e) => setEmail(e.target.value)} />
      </div>
      <div className="field">
        <label htmlFor="edit-specialization">Specializimi</label>
        <input
          id="edit-specialization"
          className="input"
          maxLength={100}
          value={specialization}
          onChange={(e) => setSpecialization(e.target.value)}
        />
      </div>
      <div>
        <button type="submit" className="btn btn-primary" disabled={busy}>
          Ruaj ndryshimet
        </button>
      </div>
    </form>
  )
}

function RoleForm({
  employee,
  busy,
  onChange,
}: {
  employee: EmployeeDetail
  busy: boolean
  onChange: (role: string) => Promise<boolean>
}) {
  const [role, setRole] = useState(employee.role)
  return (
    <form
      className="card stack"
      aria-labelledby="role-title"
      onSubmit={(e) => {
        e.preventDefault()
        void onChange(role)
      }}
    >
      <h2 id="role-title" className="card-title">
        Roli
      </h2>
      <div className="field">
        <label htmlFor="edit-role">Roli</label>
        <select id="edit-role" className="input" value={role} onChange={(e) => setRole(e.target.value)}>
          {Object.values(StaffRoles).map((r) => (
            <option key={r} value={r}>
              {roleLabel(r)}
            </option>
          ))}
        </select>
      </div>
      <div>
        <button type="submit" className="btn btn-secondary" disabled={busy || role === employee.role}>
          Ndrysho rolin
        </button>
      </div>
    </form>
  )
}
