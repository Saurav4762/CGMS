import type { ReactNode } from 'react'

export function AccessLayout({ children }: { children: ReactNode }) {
  return (
    <main className="portal">
      <section className="access-content" aria-labelledby="access-heading">
        <header className="access-brand">
          <span className="brand-mark" aria-hidden="true">C</span>
          <div><strong>CGMS</strong><p>Compliance &amp; Grievance Management System</p></div>
        </header>
        {children}
      </section>
    </main>
  )
}
