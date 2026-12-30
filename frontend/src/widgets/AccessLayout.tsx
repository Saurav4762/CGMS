import { useContext } from 'react'
import type { ReactNode } from 'react'
import { BrandMark } from './BrandMark'
import { OrganizationContext } from '../shared/organizationContext'

export function AccessLayout({ children, signIn = false }: { children: ReactNode; signIn?: boolean }) {
  const organization = useContext(OrganizationContext)
  return (
    <main className="portal">
      <section className={signIn ? 'access-content sign-in-content' : 'access-content'} aria-labelledby="access-heading">
        <header className="access-brand">
          <BrandMark />
          <div><strong>CGMS</strong><p>{organization ?? 'Compliance & Grievance Management System'}</p></div>
        </header>
        {children}
      </section>
    </main>
  )
}
