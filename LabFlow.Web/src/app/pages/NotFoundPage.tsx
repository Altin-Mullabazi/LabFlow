import { Link } from 'react-router'

export function NotFoundPage() {
  return (
    <section>
      <h1>Faqja nuk u gjet</h1>
      <p>
        <Link to="/">Kthehu te kryefaqja</Link>
      </p>
    </section>
  )
}
