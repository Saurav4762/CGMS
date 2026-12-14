type ComplianceNavigationProps = {
  current: 'register' | 'review'
  onOpenAdmin?: () => void
  onOpenRegister: () => void
  onOpenReviewQueue: () => void
  onOpenTasks?: () => void
  onOpenGrievances?: () => void
}

export function ComplianceNavigation({
  current, onOpenAdmin, onOpenRegister, onOpenReviewQueue, onOpenTasks, onOpenGrievances,
}: ComplianceNavigationProps) {
  return (
    <>
      {onOpenAdmin && <button className="admin-nav-link" type="button" onClick={onOpenAdmin}>Administration</button>}
      <button className="admin-nav-link" type="button" aria-current={current === 'register' ? 'page' : undefined}
        onClick={onOpenRegister}>Obligation register</button>
      <button className="admin-nav-link" type="button" aria-current={current === 'review' ? 'page' : undefined}
        onClick={onOpenReviewQueue}>Review queue</button>
      {onOpenTasks && <button className="admin-nav-link" type="button" onClick={onOpenTasks}>My Tasks</button>}
      {onOpenGrievances && <button className="admin-nav-link" type="button" onClick={onOpenGrievances}>My grievances</button>}
    </>
  )
}
