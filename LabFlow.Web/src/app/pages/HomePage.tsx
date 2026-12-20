import { Link } from 'react-router'
import { usePageTitle } from '../../shared/usePageTitle'

const steps = ['Regjistrimi në laborator', 'Marrja e mostrës', 'Analiza dhe validimi', 'Raporti i gatshëm, njoftim me SMS']

/** Public entry page for the medical laboratory patient portal. */
export function HomePage() {
  usePageTitle('Kryefaqja')

  return (
    <section className="home-intro" aria-labelledby="home-title">
      <div className="home-copy">
        <p className="section-caption">LABFLOW · LABORATOR MJEKËSOR</p>
        <h1 id="home-title">Portali i laboratorit</h1>
        <p className="home-lead">Shikoni raportet, ndiqni ecurinë e analizave dhe printoni raportet tuaja.</p>
        <p className="home-supporting">Informacioni shfaqet pasi laboratori e regjistron dhe e përpunon kërkesën.</p>
      </div>

      <aside className="card patient-entry" aria-labelledby="patient-entry-title">
        <p className="section-caption">PËR PACIENTËT</p>
        <h2 id="patient-entry-title">Hyrje për pacientët</h2>
        <p>Hyni me kodin njëpërdorimësh të dërguar me SMS.</p>
        <Link to="/portal" className="btn btn-primary btn-block">Hyr në portal</Link>
        <p className="patient-entry-note">Kodi dërgohet vetëm në numrin e verifikuar.</p>
      </aside>

      <section className="how-it-works" aria-labelledby="how-title">
        <h2 id="how-title">Si funksionon</h2>
        <ol>
          {steps.map((step, index) => (
            <li key={step}>
              <span aria-hidden="true">{index + 1}</span>
              <p>{step}</p>
            </li>
          ))}
        </ol>
      </section>

      <aside className="staff-entry" aria-labelledby="staff-entry-title">
        <h2 id="staff-entry-title">Për stafin e laboratorit</h2>
        <p>Qasja e stafit është e ndarë nga portali i pacientit.</p>
        <Link to="/staff" className="btn btn-secondary">Hyrja e stafit</Link>
      </aside>
    </section>
  )
}
