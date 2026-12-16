export type GrievanceTargets = { acknowledgmentDueAt: string; resolutionDueAt: string }

const format = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

export function GrievanceTargetDate({ label, dueAt }: { label: string; dueAt: string }) {
  return <div><dt>{label}</dt><dd><time dateTime={dueAt}>{format.format(new Date(dueAt))}</time></dd></div>
}
