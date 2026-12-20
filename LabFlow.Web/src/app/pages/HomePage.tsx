import { Link } from 'react-router'
import { FlaskIcon, ReportIcon, ShieldIcon } from '../../shared/icons'
import { usePageTitle } from '../../shared/usePageTitle'

const features = [
  { icon: ReportIcon, title: 'Raportet e tua', text: 'Shiko rezultatet e analizave sapo laboratori t’i lëshojë.' },
  { icon: FlaskIcon, title: 'Ndiq analizat', text: 'Shiko ku ndodhet secila analizë, nga mostra deri te rezultati.' },
  { icon: ShieldIcon, title: 'E sigurt', text: 'Hyrje me kod njëpërdorimsh me SMS, pa fjalëkalim.' },
]

const steps = [
  { title: 'Regjistrimi te laboratori', text: 'Stafi regjistron kërkesën për analizat që ju duhen.' },
  { title: 'Marrja e mostrës', text: 'Mostra merret dhe pranohet në laborator.' },
  { title: 'Analiza dhe validimi', text: 'Teknikët e kryejnë analizën dhe një koleg tjetër e validon rezultatin.' },
  { title: 'Raporti i gatshëm me SMS', text: 'Merrni një SMS dhe e shihni raportin në portal.' },
]

/** The welcome page. */
export function HomePage() {
  usePageTitle('Kryefaqja')
  return (
    <>
      <section className="hero" aria-labelledby="home-title">
        <h1 id="home-title" className="hero-title">
          Laboratori juaj, i organizuar.
        </h1>
        <p className="hero-lead">Rezultatet e analizave, mostrat dhe procesi i laboratorit në një vend.</p>
        <div className="cluster">
          <Link to="/portal" className="btn btn-primary btn-lg">
            Hyr në portalin e pacientit
          </Link>
          <Link to="/staff" className="btn btn-secondary btn-lg">
            Hyrja e stafit
          </Link>
        </div>
      </section>

      <section className="section" aria-labelledby="features-title">
        <h2 id="features-title" className="visually-hidden">
          Çfarë ofron LabFlow
        </h2>
        <div className="grid">
          {features.map(({ icon: Icon, title, text }) => (
            <article key={title} className="card feature">
              <span className="feature-icon">
                <Icon />
              </span>
              <h3 className="card-title">{title}</h3>
              <p>{text}</p>
            </article>
          ))}
        </div>
      </section>

      <section className="section" aria-labelledby="how-title">
        <h2 id="how-title" className="section-title">
          Si funksionon
        </h2>
        <ol className="steps">
          {steps.map((step, index) => (
            <li key={step.title} className="step">
              <span className="step-number" aria-hidden="true">
                {index + 1}
              </span>
              <h3>
                <span className="visually-hidden">Hapi {index + 1}: </span>
                {step.title}
              </h3>
              <p>{step.text}</p>
            </li>
          ))}
        </ol>
      </section>
    </>
  )
}
