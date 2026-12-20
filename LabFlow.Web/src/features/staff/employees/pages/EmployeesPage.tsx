import { useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router'
import { Alert, EmptyState, LoadingRows } from '../../../../shared/feedback'
import { RefreshIcon } from '../../../../shared/icons'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { roleLabel, StaffRoles } from '../../roles'
import { isAbort, useStaffErrorHandler } from '../../samples/errors'
import { listEmployees } from '../api'
import type { EmployeeDetail } from '../types'

type Load = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'ready'; employees: EmployeeDetail[] }

/** All employees with filters by role and status and a text search by name or email (in the browser). */
export function EmployeesPage() {
  usePageTitle('Punonjësit')
  const handleError = useStaffErrorHandler()
  const [load, setLoad] = useState<Load>({ kind: 'loading' })
  const [version, setVersion] = useState(0)
  const [role, setRole] = useState('')
  const [onlyActive, setOnlyActive] = useState(false)
  const [query, setQuery] = useState('')

  useEffect(() => {
    const controller = new AbortController()
    listEmployees(controller.signal)
      .then((employees) => setLoad({ kind: 'ready', employees }))
      .catch((e: unknown) => {
        if (isAbort(e)) return
        const message = handleError(e)
        if (message !== null) setLoad({ kind: 'error', message })
      })
    return () => controller.abort()
  }, [version, handleError])

  const shown = useMemo(() => {
    if (load.kind !== 'ready') return []
    const q = query.trim().toLocaleLowerCase()
    return load.employees.filter(
      (e) =>
        (!role || e.role === role) &&
        (!onlyActive || e.isActive) &&
        (!q || e.fullName.toLocaleLowerCase().includes(q) || e.email.toLocaleLowerCase().includes(q)),
    )
  }, [load, role, onlyActive, query])

  return (
    <section className="stack stack-lg">
      <header className="page-header cluster cluster-between">
        <h1 className="page-title">Punonjësit</h1>
        <Link to="/staff/employees/new" className="btn btn-primary">
          Punonjës i ri
        </Link>
      </header>

      <div className="card cluster" role="search" aria-label="Filtrat e punonjësve">
        <div className="field">
          <label htmlFor="employee-search">Kërko (emër ose email)</label>
          <input
            id="employee-search"
            className="input"
            type="search"
            autoComplete="off"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor="employee-role">Roli</label>
          <select id="employee-role" className="input" value={role} onChange={(e) => setRole(e.target.value)}>
            <option value="">Të gjitha rolet</option>
            {Object.values(StaffRoles).map((r) => (
              <option key={r} value={r}>
                {roleLabel(r)}
              </option>
            ))}
          </select>
        </div>
        <div className="field">
          <label>
            <input type="checkbox" checked={onlyActive} onChange={(e) => setOnlyActive(e.target.checked)} /> Vetëm aktivët
          </label>
        </div>
      </div>

      {load.kind === 'loading' && <LoadingRows label="Duke ngarkuar punonjësit…" />}
      {load.kind === 'error' && (
        <div className="stack">
          <Alert kind="error">{load.message}</Alert>
          <div>
            <button type="button" className="btn btn-secondary" onClick={() => setVersion((v) => v + 1)}>
              <RefreshIcon />
              Provo përsëri
            </button>
          </div>
        </div>
      )}
      {load.kind === 'ready' && shown.length === 0 && <EmptyState title="Asnjë punonjës nuk përputhet me filtrat." />}
      {load.kind === 'ready' && shown.length > 0 && (
        <div className="table-wrap table-cards-wrap">
          <table className="table table-cards">
            <thead>
              <tr>
                <th scope="col">Emri</th>
                <th scope="col">Roli</th>
                <th scope="col">Email</th>
                <th scope="col">Statusi</th>
                <th scope="col">Specializimi</th>
              </tr>
            </thead>
            <tbody>
              {shown.map((e) => (
                <tr key={e.employeeId}>
                  <td data-label="Emri">
                    <Link to={`/staff/employees/${e.employeeId}`}>{e.fullName}</Link>
                  </td>
                  <td data-label="Roli">{roleLabel(e.role)}</td>
                  <td data-label="Email">{e.email}</td>
                  <td data-label="Statusi">
                    <span className={e.isActive ? 'badge badge-success' : 'badge badge-neutral'}>
                      {e.isActive ? 'Aktiv' : 'Joaktiv'}
                    </span>
                  </td>
                  <td data-label="Specializimi">{e.specialization ?? '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
