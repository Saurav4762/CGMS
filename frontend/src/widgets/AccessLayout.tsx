import type { ReactNode } from 'react'
import { BrandMark } from './BrandMark'

export function AccessLayout({ children, signIn = false }: { children: ReactNode; signIn?: boolean }) {
  return (
    <main className="portal">
      <section className={signIn ? 'access-content sign-in-content' : 'access-content'} aria-labelledby="access-heading">
        <header className="access-brand">
          <BrandMark />
          <div><strong>CGMS</strong><p>Compliance &amp; Grievance Management System</p></div>
        </header>
        {children}
      </section>
    </main>
  )
}
