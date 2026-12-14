import { FormDialog } from '../../shared/FormDialog'
import type { ReviewDecision } from './api'
import { recordReview } from './reviewApi'
import type { QueuedReview } from './reviewApi'

type ReviewDecisionDialogProps = {
  item: QueuedReview
  decision: ReviewDecision
  onSaved: () => void
  onClose: () => void
}

export function ReviewDecisionDialog({ item, decision, onSaved, onClose }: ReviewDecisionDialogProps) {
  const approve = decision === 'Approved'
  const label = approve ? 'Approve task' : 'Request changes'
  return (
    <FormDialog title={label} submitLabel={label} description={item.title} onClose={onClose}
      onSubmit={async (fields) => {
        await recordReview(item, decision, String(fields.get('note') ?? ''))
        onSaved()
      }}>
      <div className="field">
        <label htmlFor="review-note">
          {approve ? 'Approval note' : 'Changes needed'} {approve && <span className="field-hint">(optional)</span>}
        </label>
        <textarea id="review-note" name="note" maxLength={2000} required={!approve} rows={4}
          aria-describedby="review-note-hint" />
        <p className="field-hint" id="review-note-hint">
          {approve ? 'Approval marks the task Completed.' : 'Tell the owner what to change before resubmitting.'}
        </p>
      </div>
    </FormDialog>
  )
}
