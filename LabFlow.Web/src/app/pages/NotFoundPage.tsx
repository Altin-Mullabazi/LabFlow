import { Link } from 'react-router'
import { usePageTitle } from '../../shared/usePageTitle'

export function NotFoundPage() {
  usePageTitle('Faqja nuk u gjet')
  return (
    <section className="empty-state">
      <h1 className="empty-state-title">Faqja nuk u gjet</h1>
      <p>Adresa që kërkuat nuk ekziston.</p>
      <Link to="/" className="btn btn-primary">
        Kthehu te kryefaqja
      </Link>
    </section>
  )
}
