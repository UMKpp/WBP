import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { AdminField, AdminTable } from '../components/AdminUi'
import { validateForm } from '../components/AuthForm'
import { PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { getAdminItems, getAdminPage } from '../services/adminApi'
import type { UtilizationRow } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'

const datesSchema = z.object({
  startDateUtc: z.iso.date({ error: 'Choose a start date.' }),
  endDateUtc: z.iso.date({ error: 'Choose an end date.' }),
}).refine(range => range.endDateUtc > range.startDateUtc, { path: ['endDateUtc'], message: 'End date must follow the start date.' })
type ReportDates = z.infer<typeof datesSchema>

function defaultDates(): ReportDates {
  const end = new Date()
  const start = new Date(end)
  start.setUTCDate(start.getUTCDate() - 30)
  return { startDateUtc: start.toISOString().slice(0, 10), endDateUtc: end.toISOString().slice(0, 10) }
}

function groupUtilization(rows: UtilizationRow[], group: 'office' | 'type') {
  const totals = new Map<string, { label: string; available: number; booked: number }>()
  for (const row of rows) {
    const key = group === 'office' ? row.officeId : String(row.type)
    const label = group === 'office' ? row.officeName : row.type === 1 ? 'Room' : 'Desk'
    const total = totals.get(key) ?? { label, available: 0, booked: 0 }
    total.available += row.availableMinutes
    total.booked += row.bookedMinutes
    totals.set(key, total)
  }
  return [...totals.entries()]
}

export function AdminReportsPage() {
  const [range, setRange] = useState(defaultDates)
  const [page, setPage] = useState(1)
  const { register, handleSubmit, setError, formState: { errors } } = useForm<ReportDates>({ defaultValues: range })
  const utilization = useQuery({ queryKey: ['admin', 'utilization', range],
    queryFn: ({ signal }) => getAdminItems('admin/reports/utilization', range, signal) })
  const ranking = useQuery({ queryKey: ['admin', 'ranking', range, page],
    queryFn: ({ signal }) => getAdminPage('admin/reports/most-booked-resources', { ...range, page }, signal) })

  return <>
    <PageHeading title="Utilization reports" />
    <form className="wbp-panel p-3 mb-4" noValidate onSubmit={handleSubmit(values => {
      const valid = validateForm(datesSchema, values, setError)
      if (valid) { setRange(valid); setPage(1) }
    })}>
      <p className="text-body-secondary">The start date is included. The end date is excluded. Dates use UTC.</p>
      <div className="row g-2">
        <div className="col-12 col-sm-6"><AdminField id="report-start" label="Start date (UTC)" type="date"
          registration={register('startDateUtc')} error={errors.startDateUtc?.message} /></div>
        <div className="col-12 col-sm-6"><AdminField id="report-end" label="End date (UTC, excluded)" type="date"
          registration={register('endDateUtc')} error={errors.endDateUtc?.message} /></div>
      </div>
      <button type="submit" className="btn btn-primary">Run report</button>
    </form>
    <p className="text-body-secondary">Utilization is confirmed booked minutes divided by the calendar minutes of currently active resources.
      The API clips Approved and Completed bookings to the selected range. Office and resource-type totals use summed minutes.</p>
    <p className="text-body-secondary">The ranking counts Approved and Completed bookings that overlap the range, including bookings on inactive resources.
      Reports use the current office and resource type.</p>
    {utilization.isPending && <LoadingState message="Loading utilization..." />}
    {utilization.isError && <ErrorState message={errorMessage(utilization.error)} retry={() => { void utilization.refetch() }} />}
    {utilization.data && (utilization.data.length ? (
      <div className="row g-3 mb-4">
        {(['office', 'type'] as const).map(group => (
          <section className="col-12 col-xl-6" key={group}>
            <div className="wbp-panel p-3 h-100">
              <h2 className="h5">{group === 'office' ? 'Utilization by office' : 'Utilization by resource type'}</h2>
              {groupUtilization(utilization.data, group).map(([key, row]) => {
                const percentage = row.available ? 100 * row.booked / row.available : 0
                return <div className="mt-3" key={key}>
                  <div className="d-flex flex-wrap gap-2 justify-content-between"><span>{row.label}</span><strong>{percentage.toFixed(2)}%</strong></div>
                  <div className="progress" aria-hidden="true"><div className="progress-bar" style={{ width: `${Math.min(percentage, 100)}%` }} /></div>
                </div>
              })}
            </div>
          </section>
        ))}
      </div>
    ) : <EmptyState title="No active resources in this report" />)}
    <section className="mt-4">
      <h2 className="h5">Most-booked resources</h2>
      {ranking.isPending && <LoadingState message="Loading rankings..." />}
      {ranking.isError && <ErrorState message={errorMessage(ranking.error)} retry={() => { void ranking.refetch() }} />}
      {ranking.data && <>
        {ranking.data.items.length ? <AdminTable headings={['Resource', 'Office', 'Type', 'Bookings']} label="Most-booked resources">
          {ranking.data.items.map(resource => <tr key={resource.resourceId}>
            <th scope="row" className="text-break">{resource.resourceName}</th><td>{resource.officeName}</td>
            <td>{resource.type === 1 ? 'Room' : 'Desk'}</td><td>{resource.bookingCount}</td>
          </tr>)}
        </AdminTable> : <EmptyState title="No confirmed bookings in this period" />}
        <Pagination result={ranking.data} changePage={setPage} label="Ranking pages" />
      </>}
    </section>
  </>
}
