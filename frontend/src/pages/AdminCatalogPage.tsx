import { WorkspaceIcon } from '../components/WorkspaceIcon'
﻿import { useState } from 'react'
import { useLocation } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { AdminField, AdminSearch, AdminTable, wholeNumber } from '../components/AdminUi'
import { validateForm } from '../components/AuthForm'
import { PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { refreshAdminData } from '../hooks/adminQueries'
import { deleteAdminRecord, getAdminItems, getAdminPage, saveAdminRecord } from '../services/adminApi'
import type { Floor, Office } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'
import type { CatalogItem } from '../types/bookings'

type Catalog = 'offices' | 'floors' | 'amenities'
type CatalogRecord = CatalogItem | Floor | Office
const titles = { offices: ['Offices', 'office'], floors: ['Floors', 'floor'], amenities: ['Amenities', 'amenity'] }
const requiredName = z.string().trim().min(1, 'Enter a name.').max(100, 'Use 100 characters or fewer.')

export function AdminCatalogPage({ kind }: { kind: Catalog }) {
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const [officeId, setOfficeId] = useState('')
  const location = useLocation()
  const [editing, setEditing] = useState<CatalogRecord | 'new' | undefined>(location.state?.create === true ? 'new' : undefined)
  const [deleting, setDeleting] = useState<CatalogRecord>()
  const [notice, setNotice] = useState('')
  const client = useQueryClient()
  const [title, singular] = titles[kind]
  const catalog = useQuery({ queryKey: ['admin', kind, page, search, officeId],
    queryFn: ({ signal }) => getAdminPage(kind, { page, search, officeId }, signal) })
  const offices = useQuery({ queryKey: ['admin', 'office-options'],
    queryFn: ({ signal }) => getAdminItems('offices', {}, signal), enabled: kind === 'floors' })
  const remove = useMutation({
    mutationFn: (record: CatalogRecord) => deleteAdminRecord(kind, record.id),
    onSuccess: () => {
      setDeleting(undefined)
      setNotice('')
      if (catalog.data?.items.length === 1 && page > 1) setPage(page - 1)
      refreshAdminData(client)
    },
  })

  function label(record: CatalogRecord) {
    return 'floorNumber' in record ? `Floor ${record.floorNumber}` : record.name
  }

  function confirmDelete(record: CatalogRecord) {
    setDeleting(record)
    setEditing(undefined)
    setNotice('')
    remove.reset()
  }

  return <>
    <PageHeading title={title}>
      <button className="btn btn-primary" onClick={() => { setEditing('new'); setDeleting(undefined); setNotice(''); remove.reset() }}>
        <WorkspaceIcon name="add" /> Add {singular}
      </button>
    </PageHeading>
    {notice && <p className="alert alert-success" role="status">{notice}</p>}
    {kind === 'floors' && offices.isPending && <LoadingState message="Loading offices..." />}
    {kind === 'floors' && offices.isError && <ErrorState message={errorMessage(offices.error)} retry={() => { void offices.refetch() }} />}
    {editing && (kind !== 'floors' || offices.data) && (
      <CatalogForm key={editing === 'new' ? 'new' : editing.id} kind={kind} singular={singular}
        record={editing === 'new' ? undefined : editing} offices={offices.data ?? []}
        onDelete={editing === 'new' ? undefined : () => confirmDelete(editing)}
        onCancel={() => setEditing(undefined)} onSaved={() => {
          setEditing(undefined); setNotice(`The ${singular} was saved.`); refreshAdminData(client)
        }} />
    )}
    {deleting && <section className="wbp-panel p-3 mb-3" aria-label="Confirm deletion">
      <p>Permanently delete <strong>{label(deleting)}</strong>?</p>
      {remove.isError && <ErrorState message={errorMessage(remove.error)} />}
      <div className="d-flex flex-wrap gap-2">
        <button className="btn btn-danger" disabled={remove.isPending} onClick={() => remove.mutate(deleting)}>Confirm deletion</button>
        <button className="btn btn-outline-secondary" disabled={remove.isPending} onClick={() => setDeleting(undefined)}>Keep {singular}</button>
      </div>
    </section>}
    <div className="d-flex flex-wrap gap-3 mb-2">
      <AdminSearch label={kind === 'floors' ? 'Search by office' : `Search ${kind}`} value={search}
        onChange={value => { setSearch(value); setPage(1) }} />
      {kind === 'floors' && <label className="form-label wbp-input-width">Office
        <select className="form-select" value={officeId} onChange={event => { setOfficeId(event.target.value); setPage(1) }}>
          <option value="">All offices</option>
          {offices.data?.map(office => <option key={office.id} value={office.id}>{office.name}</option>)}
        </select>
      </label>}
    </div>
    {catalog.isPending && <LoadingState />}
    {catalog.isError && <ErrorState message={errorMessage(catalog.error)} retry={() => { void catalog.refetch() }} />}
    {catalog.data && <>
      {catalog.data.items.length ? <AdminTable headings={[kind === 'floors' ? 'Floor' : 'Name',
        ...(kind === 'offices' ? ['Location'] : kind === 'floors' ? ['Office'] : []), 'Actions']} label={title}>
        {catalog.data.items.map(record => <tr key={record.id}>
          <th scope="row" className="text-break">{label(record)}</th>
          {'location' in record && <td className="text-break">{record.location}</td>}
          {'officeId' in record && <td>{offices.data?.find(office => office.id === record.officeId)?.name ?? 'Office unavailable'}</td>}
          <td><div className="d-flex flex-wrap gap-1">
            <button className="btn btn-sm btn-outline-primary" aria-label={`Edit ${label(record)}`}
              onClick={() => { setEditing(record); setDeleting(undefined); setNotice('') }}><WorkspaceIcon name="edit" /> Edit</button>
            {kind !== 'amenities' && <button className="btn btn-sm btn-outline-danger" aria-label={`Delete ${label(record)}`}
              disabled={remove.isPending} onClick={() => confirmDelete(record)}><WorkspaceIcon name="delete" /> Delete</button>}
          </div></td>
        </tr>)}
      </AdminTable> : <EmptyState title={`No matching ${kind}`} />}
      <Pagination result={catalog.data} changePage={setPage} label={`${title} pages`} />
    </>}
  </>
}

function CatalogForm({ kind, singular, record, offices, onSaved, onCancel, onDelete }: {
  kind: Catalog; singular: string; record?: CatalogRecord; offices: Office[]; onSaved: () => void; onCancel: () => void; onDelete?: () => void
}) {
  const schema = z.object({
    name: kind === 'floors' ? z.string() : requiredName,
    location: kind === 'offices' ? z.string().trim().min(1, 'Enter a location.').max(200, 'Use 200 characters or fewer.') : z.string(),
    officeId: kind === 'floors' ? z.string().min(1, 'Choose an office.') : z.string(),
    floorNumber: kind === 'floors' ? wholeNumber(-2_147_483_648) : z.string(),
  })
  type Fields = z.infer<typeof schema>
  const { register, handleSubmit, setError, formState: { errors } } = useForm<Fields>({ defaultValues: {
    name: record && 'name' in record ? record.name : '', location: record && 'location' in record ? record.location : '',
    officeId: record && 'officeId' in record ? record.officeId : '',
    floorNumber: record && 'floorNumber' in record ? String(record.floorNumber) : '',
  } })
  const save = useMutation({
    mutationFn: (fields: Fields) => {
      if (kind === 'floors') {
        return saveAdminRecord(kind, record?.id, { officeId: fields.officeId, floorNumber: Number(fields.floorNumber) })
      }
      const details = kind === 'offices' ? { name: fields.name, location: fields.location } : { name: fields.name }
      return saveAdminRecord(kind, record?.id, details)
    },
    onSuccess: onSaved,
  })

  return <form className="wbp-panel wbp-auth-panel p-3 p-md-4 mb-3" noValidate onSubmit={handleSubmit(values => {
    const valid = validateForm(schema, values, setError)
    if (valid && !save.isPending) save.mutate(valid)
  })}>
    <h2 className="h5">{record ? 'Edit' : 'Add'} {singular}</h2>
    {save.isError && <ErrorState message={errorMessage(save.error)} />}
    {kind === 'floors' ? <>
      <AdminField id="catalog-office" focus label="Office" registration={register('officeId')} error={errors.officeId?.message}
        options={[{ label: 'Choose an office', value: '' }, ...offices.map(office => ({ label: office.name, value: office.id }))]} />
      <AdminField id="floor-number" label="Floor number" type="number" registration={register('floorNumber')} error={errors.floorNumber?.message} />
    </> : <AdminField id="catalog-name" focus label="Name" registration={register('name')} error={errors.name?.message} />}
    {kind === 'offices' && <AdminField id="catalog-location" label="Location" registration={register('location')} error={errors.location?.message} />}
    <div className="d-flex flex-wrap gap-2">
      <button className="btn btn-primary" type="submit" disabled={save.isPending}>Save {singular}</button>
      <button className="btn btn-outline-secondary" type="button" onClick={onCancel} disabled={save.isPending}>Cancel</button>
      {onDelete && <button className="btn btn-outline-danger" type="button" onClick={onDelete} disabled={save.isPending}>Delete {singular}</button>}
    </div>
  </form>
}
