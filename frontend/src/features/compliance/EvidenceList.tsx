import type { Evidence } from './api'

const submittedDate = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

export function EvidenceList({ files, downloadUrl }: { files: Evidence[]; downloadUrl: (id: string) => string }) {
  return (
    <ul className="evidence-list">
      {files.map((file) => (
        <li key={file.id}>
          <a href={downloadUrl(file.id)}>{file.fileName}</a>
          <time dateTime={file.submittedAt}>{submittedDate.format(new Date(file.submittedAt))}</time>
          {file.note && <p>{file.note}</p>}
        </li>
      ))}
    </ul>
  )
}
