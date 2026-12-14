import type { ReactNode } from 'react'

export function AccessLayout({ children }: { children: ReactNode }) {
  return (
    <main className="portal">
      <header className="identity-panel">
        <div className="wordmark">
          <span className="wordmark-icon" aria-hidden="true"><i /><i /><i /></span>
          <span>CGMS</span>
        </div>
        <p className="product-name">Compliance &amp;<br className="desktop-break" /> Grievance<br className="desktop-break" /> Management System</p>
      </header>
      <section className="access-panel" aria-labelledby="access-heading">
        <div className="access-content">{children}</div>
      </section>
    </main>
  )
}
