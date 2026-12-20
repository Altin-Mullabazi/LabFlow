import { Link } from 'react-router'
import { usePageTitle } from '../../shared/usePageTitle'

const steps = ['Regjistrimi në laborator', 'Marrja e mostrës', 'Analiza dhe validimi', 'Raporti i gatshëm, njoftim me SMS']

/** Public, factual introduction to the medical laboratory portal. */
export function HomePage() {
  usePageTitle('Kryefaqja')
  return <div className="home-clinical">
    <section className="home-intro" aria-labelledby="home-title"><div><p className="section-caption">LABFLOW · LABORATOR MJEKËSOR</p><h1 id="home-title">Portali i laboratorit</h1><p>Pacientët mund të shohin raportet e lëshuara, të ndjekin ecurinë e analizave të kërkuara dhe të printojnë raportet e tyre.</p><p>Informacioni shfaqet vetëm pasi laboratori e ka regjistruar dhe përpunuar kërkesën.</p><section className="how-it-works" aria-labelledby="how-title"><h2 id="how-title">Si funksionon</h2><ol>{steps.map((step, index) => <li key={step}><span>{index + 1}</span>{step}</li>)}</ol></section></div>
      <aside className="home-actions"><div className="card patient-entry"><p className="section-caption">PËR PACIENTËT</p><h2>Hyrje për pacientët</h2><p>Hyni me kodin njëpërdorimësh të dërguar me SMS.</p><Link to="/portal" className="btn btn-primary btn-block">Hyr në portal</Link></div><div className="staff-entry"><h2>Për stafin e laboratorit</h2><p>Qasja e stafit është e ndarë nga portali i pacientit.</p><Link to="/staff" className="btn btn-secondary">Hyrja e stafit</Link></div></aside>
    </section>
    <aside className="privacy-notice"><strong>Privatësia</strong><p>Hyrja përdor kod njëpërdorimësh me SMS. Nuk ruhet fjalëkalim.</p></aside>
  </div>
}
