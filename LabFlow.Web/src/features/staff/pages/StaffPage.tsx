import { usePageTitle } from '../../../shared/usePageTitle'
import { roleLabel } from '../roles'
import { getProfile } from '../session'

/** The first staff page: a welcome until the dashboard comes. */
export function StaffPage() {
  usePageTitle('Stafi')
  const profile = getProfile()

  return (
    <section className="stack">
      <header className="page-header">
        <h1 className="page-title">Mirë se vini{profile ? `, ${profile.fullName}` : ''}</h1>
        {profile && <p className="page-subtitle">Jeni kyçur si {roleLabel(profile.role)}.</p>}
      </header>
    </section>
  )
}
