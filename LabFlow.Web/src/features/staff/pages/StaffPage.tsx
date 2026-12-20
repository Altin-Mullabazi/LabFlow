import { useEffect, useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { Alert, LoadingRows } from '../../../shared/feedback'
import { RefreshIcon } from '../../../shared/icons'
import { usePageTitle } from '../../../shared/usePageTitle'
import { listEmployees } from '../employees/api'
import { staffNavItems } from '../nav'
import { getPendingValidation, getWorklist } from '../processing/api'
import { roleLabel, StaffRoles } from '../roles'
import { isAbort, useStaffErrorHandler } from '../samples/errors'
import { getProfile } from '../session'

/** Size of the pages read for the counts: the API's maximum, so a count of 100 means "100 or more". */
const countPageSize = 100

const countText = (n: number) => (n >= countPageSize ? `${countPageSize}+` : String(n))

interface Stat {
  label: string
  value: string
  detail?: string
}

type Load = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'ready'; stats: Stat[] }

/** Counts for the role, read from existing endpoints only; a lab employee has none to read. */
function loadStats(role: string, employeeId: number, signal: AbortSignal): Promise<Stat[]> | null {
  if (role === StaffRoles.Technician) {
    return Promise.all([
      getWorklist(employeeId, 1, signal, countPageSize),
      getPendingValidation(1, signal, countPageSize),
    ]).then(([work, pending]) => [
      {
        label: 'Analiza në pritje',
        value: countText(work.length),
        detail: `urgjente: ${work.filter((w) => w.priority === 'Urgent').length}`,
      },
      { label: 'Rezultate për validim', value: countText(pending.length) },
    ])
  }
  if (role === StaffRoles.Administrator) {
    return listEmployees(signal).then((employees) => {
      const active = employees.filter((e) => e.isActive)
      return Object.values(StaffRoles).map((r) => ({
        label: `${roleLabel(r)} aktivë`,
        value: String(active.filter((e) => e.role === r).length),
      }))
    })
  }
  return null
}

function QuickLinks({ children }: { children: ReactNode }) {
  return (
    <nav className="card stack" aria-label="Lidhje të shpejta">
      <h2 className="card-title">Lidhje të shpejta</h2>
      <div className="cluster">{children}</div>
    </nav>
  )
}

/** The staff home page: who is signed in, counts for the role and quick links. */
export function StaffPage() {
  usePageTitle('Stafi')
  const profile = getProfile()
  const role = profile?.role ?? ''
  const handleError = useStaffErrorHandler()
  const [load, setLoad] = useState<Load>({ kind: 'loading' })
  const [version, setVersion] = useState(0)
  const employeeId = profile?.employeeId ?? null
  const hasStats = role === StaffRoles.Technician || role === StaffRoles.Administrator

  useEffect(() => {
    if (employeeId === null) return
    const controller = new AbortController()
    const pending = loadStats(role, employeeId, controller.signal)
    if (pending === null) return
    pending
      .then((stats) => setLoad({ kind: 'ready', stats }))
      .catch((e: unknown) => {
        if (isAbort(e)) return
        const message = handleError(e)
        if (message !== null) setLoad({ kind: 'error', message })
      })
    return () => controller.abort()
  }, [employeeId, role, version, handleError])

  const hasPatients = staffNavItems.some((item) => item.to === '/staff/patients')

  return (
    <section className="stack stack-lg">
      <header className="page-header cluster cluster-between">
        <div>
          <h1 className="page-title">Mirë se vini{profile ? `, ${profile.fullName}` : ''}</h1>
          {profile && <p className="page-subtitle">Jeni kyçur si {roleLabel(profile.role)}.</p>}
        </div>
        <Link to="/staff/account" className="btn btn-secondary btn-sm">
          Ndrysho fjalëkalimin
        </Link>
      </header>

      {hasStats && load.kind === 'loading' && <LoadingRows label="Duke ngarkuar përmbledhjen…" count={2} className="skeleton-card" />}
      {hasStats && load.kind === 'error' && (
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
      {hasStats && load.kind === 'ready' && (
        <div className="grid">
          {load.stats.map((stat) => (
            <div key={stat.label} className="card stack stack-sm" data-testid="stat">
              <p className="muted">{stat.label}</p>
              <p className="page-title">{stat.value}</p>
              {stat.detail && <p>{stat.detail}</p>}
            </div>
          ))}
        </div>
      )}

      {role === StaffRoles.Technician && (
        <QuickLinks>
          <Link to="/staff/worklist" className="btn btn-primary">
            Lista ime e punës
          </Link>
          <Link to="/staff/validation" className="btn btn-secondary">
            Validimi
          </Link>
          <Link to="/staff/samples" className="btn btn-secondary">
            Gjej mostër me barkod
          </Link>
        </QuickLinks>
      )}
      {role === StaffRoles.LabEmployee && (
        <>
          <p>Nisni nga regjistrimi i mostrës së mbledhur ose gjeni një mostër me barkod për ta pranuar dhe për t’i caktuar analizat.</p>
          <QuickLinks>
            <Link to="/staff/samples/new" className="btn btn-primary">
              Regjistro mostër
            </Link>
            <Link to="/staff/samples" className="btn btn-secondary">
              Gjej mostër me barkod
            </Link>
            <Link to="/staff/worklists" className="btn btn-secondary">
              Lista e punës e punonjësve
            </Link>
            {hasPatients && (
              <Link to="/staff/patients" className="btn btn-secondary">
                Pacientët
              </Link>
            )}
          </QuickLinks>
        </>
      )}
      {role === StaffRoles.Administrator && (
        <QuickLinks>
          <Link to="/staff/employees" className="btn btn-primary">
            Punonjësit
          </Link>
          <Link to="/staff/worklists" className="btn btn-secondary">
            Lista e punës e punonjësve
          </Link>
          <Link to="/staff/samples" className="btn btn-secondary">
            Mostrat
          </Link>
        </QuickLinks>
      )}
    </section>
  )
}
