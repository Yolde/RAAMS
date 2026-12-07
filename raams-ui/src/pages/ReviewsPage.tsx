import {
  Badge, Button, DataGrid, DataGridBody, DataGridCell, DataGridHeader,
  DataGridHeaderCell, DataGridRow, Dialog, DialogActions, DialogBody,
  DialogContent, DialogSurface, DialogTitle, Field, MessageBar,
  MessageBarBody, Select, Spinner, TableCellLayout, Text, Textarea,
  createTableColumn, makeStyles, tokens,
} from '@fluentui/react-components'
import type { TableColumnDefinition } from '@fluentui/react-components'
import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import { getErrorMessage } from '../api/errors'
import { useActions, useAllReviews, useCreateReview, useReviews } from '../api/queries'
import type { Action, CreateReview, Review } from '../api/types'
import { usePermissions } from '../context/RoleContext'

const PAGE_SIZE = 200

const reasonOptions = [
  { value: 'OverdueCompletion', label: 'Due date was in the past' },
  { value: 'IncompleteAction', label: 'Action taken was incomplete' },
  { value: 'IrrelevantAction', label: 'Action taken was irrelevant to the finding' },
  { value: 'MissingEvidence', label: 'No documented evidence attached' },
  { value: 'UnauthorizedChange', label: 'Unauthorized change' },
  { value: 'Other', label: 'Other' },
]

const reasonLabels = Object.fromEntries(reasonOptions.map((item) => [item.value, item.label]))

const useStyles = makeStyles({
  page: { display: 'flex', flexDirection: 'column', gap: '20px' },
  section: { display: 'flex', flexDirection: 'column', gap: '12px' },
  tabs: { display: 'flex', gap: '8px', flexWrap: 'wrap' },
  table: { overflowX: 'auto' },
  grid: { minWidth: '950px' },
  buttons: { display: 'flex', gap: '8px', flexWrap: 'wrap' },
  pagination: { display: 'flex', alignItems: 'center', gap: '12px', flexWrap: 'wrap' },
  dialogContent: { display: 'flex', flexDirection: 'column', gap: '12px' },
  restricted: { color: tokens.colorNeutralForegroundDisabled },
})

type ReviewTab = 'queue' | 'history'

function OutcomeBadge({ outcome }: { outcome: string }) {
  return outcome === 'Effective'
    ? <Badge color="success">Effective</Badge>
    : <Badge color="danger">Ineffective</Badge>
}

function formatDate(value: string | null | undefined) {
  if (!value) return '—'
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString()
}

export function ReviewsPage() {
  const styles = useStyles()
  const { hasPermission, hasRole } = usePermissions()
  const [tab, setTab] = useState<ReviewTab>('queue')
  const [page, setPage] = useState(1)
  const [selection, setSelection] = useState<Action | null>(null)
  const [outcome, setOutcome] = useState<'Effective' | 'Ineffective'>('Effective')
  const [reasonCode, setReasonCode] = useState('')
  const [comments, setComments] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [success, setSuccess] = useState<string | null>(null)

  const canView = hasPermission('Reviews') || hasRole('GRA') || hasRole('SuperAdmin')
  const canRecord = canView && (hasRole('GRA') || hasRole('Reviewer'))

  const actionsQuery = useActions(
    { status: 'Closed', page, pageSize: PAGE_SIZE },
  )
  const reviewsQuery = useReviews({ page, pageSize: PAGE_SIZE })
  const allReviewsQuery = useAllReviews()
  const createMutation = useCreateReview()

  const reviewedActionIds = useMemo(
    () => new Set((allReviewsQuery.data ?? []).map((review) => review.actionId)),
    [allReviewsQuery.data],
  )

  const queue = useMemo(
    () => (actionsQuery.data?.items ?? []).filter((action) => !reviewedActionIds.has(action.id)),
    [actionsQuery.data, reviewedActionIds],
  )

  const pending = createMutation.isPending

  function openReview(action: Action) {
    setSelection(action)
    setOutcome('Effective')
    setReasonCode('')
    setComments('')
    setError(null)
    setSuccess(null)
  }

  function closeReview() {
    if (pending) return
    setSelection(null)
    setError(null)
  }

  async function submitReview(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!selection || pending) return

    setError(null)

    if (outcome === 'Ineffective' && !reasonCode) {
      setError('Please select a reason for the ineffective review.')
      return
    }

    const dto: CreateReview = {
      actionId: selection.id,
      outcome,
      reasonCode: reasonCode || null,
      comments: comments.trim() || null,
    }

    try {
      await createMutation.mutateAsync(dto)
      setSuccess(
        outcome === 'Ineffective'
          ? `Review recorded. ${selection.referenceNumber} has been reopened.`
          : `Review recorded. ${selection.referenceNumber} remains closed.`,
      )
      setSelection(null)
      setComments('')
      setReasonCode('')
      setPage(1)
    } catch (reason) {
      setError(getErrorMessage(reason))
    }
  }

  const queueColumns: TableColumnDefinition<Action>[] = [
    createTableColumn({
      columnId: 'reference',
      renderHeaderCell: () => 'Action Reference',
      renderCell: (item) => <TableCellLayout>{item.referenceNumber}</TableCellLayout>,
    }),
    createTableColumn({
      columnId: 'finding',
      renderHeaderCell: () => 'Finding',
      renderCell: (item) => <TableCellLayout>{item.findingReference}</TableCellLayout>,
    }),
    createTableColumn({
      columnId: 'description',
      renderHeaderCell: () => 'Action Description',
      renderCell: (item) => <TableCellLayout>{item.actionDescription}</TableCellLayout>,
    }),
    createTableColumn({
      columnId: 'actionParty',
      renderHeaderCell: () => 'Action Party',
      renderCell: (item) => <TableCellLayout>{item.actionPartyName}</TableCellLayout>,
    }),
    createTableColumn({
      columnId: 'closedDate',
      renderHeaderCell: () => 'Closed Date',
      renderCell: (item) => <TableCellLayout>{formatDate(item.closedDate)}</TableCellLayout>,
    }),
    createTableColumn({
      columnId: 'review',
      renderHeaderCell: () => 'Review',
      renderCell: (item) => (
        canRecord
          ? <Button size="small" appearance="primary" onClick={() => openReview(item)}>Record Review</Button>
          : <Text className={styles.restricted}>View only</Text>
      ),
    }),
  ]

  const historyColumns: TableColumnDefinition<Review>[] = [
    createTableColumn({
      columnId: 'reference',
      renderHeaderCell: () => 'Action Reference',
      renderCell: (item) => <TableCellLayout>{item.actionReference}</TableCellLayout>,
    }),
    createTableColumn({
      columnId: 'outcome',
      renderHeaderCell: () => 'Outcome',
      renderCell: (item) => <TableCellLayout><OutcomeBadge outcome={item.outcome} /></TableCellLayout>,
    }),
    createTableColumn({
      columnId: 'reason',
      renderHeaderCell: () => 'Reason',
      renderCell: (item) => (
        <TableCellLayout>{item.reasonCode ? reasonLabels[item.reasonCode] ?? item.reasonCode : '—'}</TableCellLayout>
      ),
    }),
    createTableColumn({
      columnId: 'reviewer',
      renderHeaderCell: () => 'Reviewer',
      renderCell: (item) => <TableCellLayout>{item.reviewerName}</TableCellLayout>,
    }),
    createTableColumn({
      columnId: 'reviewedAt',
      renderHeaderCell: () => 'Review Date',
      renderCell: (item) => <TableCellLayout>{formatDate(item.reviewedAt)}</TableCellLayout>,
    }),
    createTableColumn({
      columnId: 'comments',
      renderHeaderCell: () => 'Comments',
      renderCell: (item) => <TableCellLayout>{item.comments || '—'}</TableCellLayout>,
    }),
  ]

  if (!canView) {
    return (
      <section className={styles.page}>
        <Text as="h1" size={700} weight="semibold">Reviews</Text>
        <MessageBar intent="error">
          <MessageBarBody>You do not have permission to access the Reviews module.</MessageBarBody>
        </MessageBar>
      </section>
    )
  }

  const history = reviewsQuery.data?.items ?? []
  const totalPages = tab === 'queue'
    ? Math.max(1, (actionsQuery.data?.totalPages ?? 1))
    : Math.max(1, (reviewsQuery.data?.totalPages ?? 1))

  return (
    <section className={styles.page}>
      <Text as="h1" size={700} weight="semibold">Reviews</Text>

      {success && <MessageBar intent="success"><MessageBarBody>{success}</MessageBarBody></MessageBar>}

      <div className={styles.tabs}>
        <Button appearance={tab === 'queue' ? 'primary' : 'secondary'}
          onClick={() => { setTab('queue'); setPage(1) }}>
          Review Queue
        </Button>
        <Button appearance={tab === 'history' ? 'primary' : 'secondary'}
          onClick={() => { setTab('history'); setPage(1) }}>
          Review History
        </Button>
      </div>

      {tab === 'queue' && (
        <section className={styles.section}>
          <Text size={400} weight="semibold">Closed Actions Awaiting Review</Text>
          <Text size={200}>Review action closure effectiveness and confirm whether the action adequately addresses its finding.</Text>
          {actionsQuery.isPending || allReviewsQuery.isPending
            ? <Spinner label="Loading review queue..." />
            : actionsQuery.error
              ? <MessageBar intent="error"><MessageBarBody>{getErrorMessage(actionsQuery.error)}</MessageBarBody></MessageBar>
              : allReviewsQuery.error
                ? <MessageBar intent="error"><MessageBarBody>{getErrorMessage(allReviewsQuery.error)}</MessageBarBody></MessageBar>
                : queue.length === 0
                  ? <Text>No closed actions are awaiting review on the retrieved page.</Text>
                  : (
                    <>
                      <div className={styles.table}>
                        <DataGrid items={queue} columns={queueColumns} getRowId={(item) => item.id} className={styles.grid}>
                          <DataGridHeader>
                            <DataGridRow>{({ renderHeaderCell }) => <DataGridHeaderCell>{renderHeaderCell()}</DataGridHeaderCell>}</DataGridRow>
                          </DataGridHeader>
                          <DataGridBody<Action>>
                            {({ item, rowId }) => (
                              <DataGridRow<Action> key={rowId}>
                                {({ renderCell }) => <DataGridCell>{renderCell(item)}</DataGridCell>}
                              </DataGridRow>
                            )}
                          </DataGridBody>
                        </DataGrid>
                      </div>
                      <div className={styles.pagination}>
                        <Button disabled={page <= 1} onClick={() => setPage((value) => value - 1)}>Previous</Button>
                        <Text>Page {page} of {totalPages} ({actionsQuery.data?.totalCount ?? 0} closed actions)</Text>
                        <Button disabled={page >= totalPages} onClick={() => setPage((value) => value + 1)}>Next</Button>
                      </div>
                    </>
                  )}
        </section>
      )}

      {tab === 'history' && (
        <section className={styles.section}>
          <Text size={400} weight="semibold">Review History</Text>
          {reviewsQuery.isPending
            ? <Spinner label="Loading review history..." />
            : reviewsQuery.error
              ? <MessageBar intent="error"><MessageBarBody>{getErrorMessage(reviewsQuery.error)}</MessageBarBody></MessageBar>
              : history.length === 0
                ? <Text>No reviews have been recorded.</Text>
                : (
                  <>
                    <div className={styles.table}>
                      <DataGrid items={history} columns={historyColumns} getRowId={(item) => item.id} className={styles.grid}>
                        <DataGridHeader>
                          <DataGridRow>{({ renderHeaderCell }) => <DataGridHeaderCell>{renderHeaderCell()}</DataGridHeaderCell>}</DataGridRow>
                        </DataGridHeader>
                        <DataGridBody<Review>>
                          {({ item, rowId }) => (
                            <DataGridRow<Review> key={rowId}>
                              {({ renderCell }) => <DataGridCell>{renderCell(item)}</DataGridCell>}
                            </DataGridRow>
                          )}
                        </DataGridBody>
                      </DataGrid>
                    </div>
                    <div className={styles.pagination}>
                      <Button disabled={page <= 1} onClick={() => setPage((value) => value - 1)}>Previous</Button>
                      <Text>Page {page} of {totalPages} ({reviewsQuery.data?.totalCount ?? 0} reviews)</Text>
                      <Button disabled={page >= totalPages} onClick={() => setPage((value) => value + 1)}>Next</Button>
                    </div>
                  </>
                )}
        </section>
      )}

      <Dialog open={selection !== null} onOpenChange={(_, data) => { if (!data.open) closeReview() }}>
        <DialogSurface>
          {selection && (
            <form onSubmit={submitReview}>
              <DialogBody>
                <DialogTitle>Review Action {selection.referenceNumber}</DialogTitle>
                <DialogContent className={styles.dialogContent}>
                  {error && <MessageBar intent="error"><MessageBarBody>{error}</MessageBarBody></MessageBar>}
                  <Text weight="semibold">{selection.actionDescription}</Text>
                  <Text size={200}>Finding: {selection.findingReference}</Text>
                  <Text size={200}>Action Taken: {selection.actionTaken || 'Not supplied'}</Text>

                  <Field label="Effectiveness Outcome" required>
                    <Select
                      value={outcome}
                      onChange={(event) => {
                        const value = event.target.value as 'Effective' | 'Ineffective'
                        setOutcome(value)
                        if (value === 'Effective') setReasonCode('')
                      }}
                    >
                      <option value="Effective">Effective</option>
                      <option value="Ineffective">Ineffective</option>
                    </Select>
                  </Field>

                  {outcome === 'Ineffective' && (
                    <Field label="Reason for Ineffectiveness" required>
                      <Select value={reasonCode} onChange={(event) => setReasonCode(event.target.value)}>
                        <option value="">Select a reason</option>
                        {reasonOptions.map((item) => (
                          <option key={item.value} value={item.value}>{item.label}</option>
                        ))}
                      </Select>
                    </Field>
                  )}

                  <Field label="Review Comments" hint={outcome === 'Ineffective' ? 'Maximum 500 characters' : 'Maximum 2,000 characters'}>
                    <Textarea
                      value={comments}
                      onChange={(_, data) => setComments(data.value)}
                      maxLength={outcome === 'Ineffective' ? 500 : 2000}
                      resize="vertical"
                    />
                  </Field>
                </DialogContent>
                <DialogActions>
                  <Button type="button" onClick={closeReview} disabled={pending}>Cancel</Button>
                  <Button appearance="primary" type="submit" disabled={pending}>
                    {pending ? 'Saving...' : 'Submit Review'}
                  </Button>
                </DialogActions>
              </DialogBody>
            </form>
          )}
        </DialogSurface>
      </Dialog>
    </section>
  )
}





