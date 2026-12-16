import { WorkspaceNavButton } from './WorkspaceNavButton'
type ComplianceNavigationProps = {
  current: 'register' | 'review'
  onOpenAdmin?: () => void
  onOpenRegister: () => void
  onOpenReviewQueue: () => void
  onOpenTasks?: () => void
  onOpenGrievances?: () => void
  onOpenIntake?: () => void
}

export function ComplianceNavigation({
  current, onOpenAdmin, onOpenRegister, onOpenReviewQueue, onOpenTasks, onOpenGrievances, onOpenIntake,
}: ComplianceNavigationProps) {
  return (
    <>
      {onOpenAdmin && <WorkspaceNavButton onClick={onOpenAdmin}>Administration</WorkspaceNavButton>}
      <WorkspaceNavButton aria-current={current === 'register' ? 'page' : undefined}
        onClick={onOpenRegister}>Obligation register</WorkspaceNavButton>
      <WorkspaceNavButton aria-current={current === 'review' ? 'page' : undefined}
        onClick={onOpenReviewQueue}>Review queue</WorkspaceNavButton>
      {onOpenTasks && <WorkspaceNavButton onClick={onOpenTasks}>My Tasks</WorkspaceNavButton>}
      {onOpenGrievances && <WorkspaceNavButton onClick={onOpenGrievances}>My grievances</WorkspaceNavButton>}
      {onOpenIntake && <WorkspaceNavButton onClick={onOpenIntake}>Intake queue</WorkspaceNavButton>}
    </>
  )
}
