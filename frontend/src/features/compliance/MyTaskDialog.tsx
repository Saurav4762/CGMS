import { FormDialog } from '../../shared/FormDialog'
import { saveProgress, sendEvidence } from './myTasksApi'
import type { MyTask } from './myTasksApi'

type MyTaskDialogProps = {
  mode: 'progress' | 'evidence'
  task: MyTask
  onSaved: (task: MyTask, message: string) => void
  onClose: () => void
}

export function MyTaskDialog({ mode, task, onSaved, onClose }: MyTaskDialogProps) {
  if (mode === 'progress') {
    return (
      <FormDialog title="Update progress" submitLabel="Save progress" description={task.title}
        onClose={onClose} onSubmit={async (fields) => {
          const result = await saveProgress(task.id, String(fields.get('note') ?? ''))
          onSaved({ ...task, ...result }, 'Saved your progress.')
        }}>
        <div className="field">
          <label htmlFor="progress-note">Progress note <span className="field-hint">(optional)</span></label>
          <textarea id="progress-note" name="note" maxLength={2000} defaultValue={task.progressNote ?? ''} rows={4} />
          <p className="field-hint">Saving progress marks this task In progress.</p>
        </div>
      </FormDialog>
    )
  }

  return (
    <FormDialog title="Submit evidence" submitLabel="Submit for review" description={task.title}
      onClose={onClose} onSubmit={async (fields) => {
        const file = fields.get('file')
        if (!(file instanceof File) || file.size === 0 || file.size > 5 * 1024 * 1024) {
          throw new Error('Choose a non-empty file up to 5 MB.')
        }

        const result = await sendEvidence(task.id, fields)
        onSaved({ ...task, status: result.status, evidence: [result.evidence, ...task.evidence] }, 'Evidence submitted for review.')
      }}>
      <div className="field">
        <label htmlFor="evidence-file">Evidence file</label>
        <input id="evidence-file" className="evidence-input" name="file" type="file"
          accept=".pdf,.png,.jpg,.jpeg,.txt" required aria-describedby="evidence-file-hint" />
        <p className="field-hint" id="evidence-file-hint">PDF, PNG, JPEG, or UTF-8 text. Up to 5 MB.</p>
      </div>
      <div className="field">
        <label htmlFor="evidence-note">Note for reviewer <span className="field-hint">(optional)</span></label>
        <textarea id="evidence-note" name="note" maxLength={2000} rows={3} />
      </div>
    </FormDialog>
  )
}
