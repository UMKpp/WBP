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
import { getAdminItems, getAdminPage, saveAdminRecord, setResourceActive } from '../services/adminApi'
import type { AdminResource } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'
import type { CatalogItem } from '../types/bookings'

const resourceTypes = [{ value: '1', label: 'Room' }, { value: '2', label: 'Desk' }]
const initialFilters = { search: '', officeId: '', floorId: '', type: '1', isActive: 'true', minimumCapacity: '', amenityId: '' }

export function AdminResourcesPage() {
  const client = useQueryClient()
  const [page, setPage] = useState(1)
  const [filters, setFilters] = useState(initialFilters)
  const location = useLocation()
  const [editing, setEditing] = useState<AdminResource | 'new' | undefined>(location.state?.create === true ? 'new' : undefined)
  const [notice, setNotice] = useState('')
  const resources = useQuery({ queryKey: ['admin', 'resources', page, filters],
    queryFn: ({ signal }) => getAdminPage('resources', { ...filters, page }, signal) })
  const offices = useQuery({ queryKey: ['admin', 'office-options'], queryFn: ({ signal }) => getAdminItems('offices', {}, signal) })
  const floors = useQuery({ queryKey: ['admin', 'floor-options'], queryFn: ({ signal }) => getAdminItems('floors', {}, signal) })
  const amenities = useQuery({ queryKey: ['admin', 'amenity-options'], queryFn: ({ signal }) => getAdminItems('amenities', {}, signal) })
  const changeStatus = useMutation({
    mutationFn: (resource: AdminResource) => setResourceActive(resource.id, !resource.isActive),
    onSuccess: (_, resource) => {
      setNotice(`${resource.name} was ${resource.isActive ? 'deactivated' : 'activated'}.`)
      if (filters.isActive && resources.data?.items.length === 1 && page > 1) setPage(page - 1)
      refreshAdminData(client)
    },
  })
  const officeNames = new Map(offices.data?.map(office => [office.id, office.name]))
  const floorOptions = floors.data?.map(floor => ({ value: floor.id, label: `${officeNames.get(floor.officeId) ?? 'Office'} — floor ${floor.floorNumber}` })) ?? []
  const selectedFloors = floors.data?.filter(floor => !filters.officeId || floor.officeId === filters.officeId).map(floor => floor.id)
  const lookupError = offices.error ?? floors.error ?? amenities.error

  function filter(name: keyof typeof initialFilters, value: string) {
    setPage(1)
    setFilters(current => ({ ...current, ...(name === 'officeId' ? { floorId: '' } : {}), [name]: value }))
  }

  const options = [
    { key: 'officeId', label: 'Office', all: 'All offices', values: (offices.data ?? []).map(office => ({ value: office.id, label: office.name })) },
    { key: 'floorId', label: 'Floor', all: 'All floors', values: floorOptions.filter(floor => selectedFloors?.includes(floor.value)) },
    { key: 'type', label: 'Resource type', all: null, values: resourceTypes },
    { key: 'isActive', label: 'Active status', all: null, values: [{ value: 'true', label: 'Active' }, { value: 'false', label: 'Inactive' }] },
    { key: 'amenityId', label: 'Amenity', all: 'Any amenity', values: (amenities.data ?? []).map(amenity => ({ value: amenity.id, label: amenity.name })) },
  ] as const

  return <>
    <PageHeading title="Resources"><button className="btn btn-primary" onClick={() => { setEditing('new'); setNotice('') }}><WorkspaceIcon name="add" /> Add resource</button></PageHeading>
    {notice && <p className="alert alert-success" role="status">{notice}</p>}
    {changeStatus.isError && <ErrorState message={errorMessage(changeStatus.error)} />}
    {lookupError && <ErrorState message={errorMessage(lookupError)} retry={() => {
      void offices.refetch(); void floors.refetch(); void amenities.refetch()
    }} />}
    {editing && (offices.isPending || floors.isPending || amenities.isPending) && <LoadingState message="Loading resource options..." />}
    {editing && offices.data && floors.data && amenities.data && (floorOptions.length ? (
      <ResourceForm key={editing === 'new' ? 'new' : editing.id} resource={editing === 'new' ? undefined : editing}
        floors={floorOptions} amenities={amenities.data} onCancel={() => setEditing(undefined)} onSaved={() => {
          setEditing(undefined); setNotice('Resource saved.'); refreshAdminData(client)
        }} />
    ) : <EmptyState title="Create a floor first">A resource must belong to a floor.</EmptyState>)}
    <div className="row g-2 mb-3">
      <div className="col-12 col-sm-6 col-xl-4"><AdminSearch label="Search resources" value={filters.search}
        onChange={value => filter('search', value)} /></div>
      {options.map(option => <div key={option.key} className="col-12 col-sm-6 col-xl-4">
        <label className="form-label d-block">{option.label}
          <select className="form-select" value={filters[option.key]} onChange={event => filter(option.key, event.target.value)}>
            {option.all && <option value="">{option.all}</option>}
            {option.values.map(value => <option key={value.value} value={value.value}>{value.label}</option>)}
          </select>
        </label>
      </div>)}
      <div className="col-12 col-sm-6 col-xl-4"><label className="form-label d-block">Minimum capacity
        <input className="form-control" type="number" min={1} value={filters.minimumCapacity}
          onChange={event => filter('minimumCapacity', event.target.value)} />
      </label></div>
    </div>
    {resources.isPending && <LoadingState />}
    {resources.isError && <ErrorState message={errorMessage(resources.error)} retry={() => { void resources.refetch() }} />}
    {resources.data && <>
      {resources.data.items.length ? <AdminTable headings={['Resource', 'Location', 'Status', 'Actions']} label="Resources">
        {resources.data.items.map(resource => <tr key={resource.id}>
          <th scope="row" className="text-break">{resource.name}<div className="fw-normal small">
            {resource.type === 1 ? 'Room' : 'Desk'} · Capacity {resource.capacity}
          </div><div className="fw-normal small">{resource.amenities.map(amenity => amenity.name).join(', ')}</div></th>
          <td>{floorOptions.find(floor => floor.value === resource.floorId)?.label ?? officeNames.get(resource.officeId)}</td>
          <td><span className={`badge ${resource.isActive ? 'text-bg-success' : 'text-bg-secondary'}`}>{resource.isActive ? 'Active' : 'Inactive'}</span></td>
          <td><div className="d-flex flex-wrap gap-1">
            <button className="btn btn-sm btn-outline-primary" aria-label={`Edit ${resource.name}`}
              onClick={() => { setEditing(resource); setNotice('') }}><WorkspaceIcon name="edit" /> Edit</button>
            <button className="btn btn-sm btn-outline-secondary" disabled={changeStatus.isPending}
              onClick={() => { if (editing !== 'new' && editing?.id === resource.id) setEditing(undefined); changeStatus.mutate(resource) }}>
              {resource.isActive ? 'Deactivate' : 'Activate'}
            </button>
          </div></td>
        </tr>)}
      </AdminTable> : <EmptyState title="No matching resources" />}
      <Pagination result={resources.data} changePage={setPage} label="Resource pages" />
    </>}
  </>
}

const resourceSchema = z.object({
  name: z.string().trim().min(1, 'Enter a resource name.').max(100, 'Use 100 characters or fewer.'),
  type: z.enum(['1', '2']),
  capacity: wholeNumber(1),
  floorId: z.string().min(1, 'Choose a floor.'),
  amenityIds: z.array(z.string()),
  isActive: z.boolean(),
})

function ResourceForm({ resource, floors, amenities, onSaved, onCancel }: {
  resource?: AdminResource; floors: { value: string; label: string }[]; amenities: CatalogItem[]
  onSaved: () => void; onCancel: () => void
}) {
  type Fields = z.infer<typeof resourceSchema>
  const { register, handleSubmit, setError, formState: { errors } } = useForm<Fields>({ defaultValues: {
    name: resource?.name ?? '', type: resource?.type === 2 ? '2' : '1', capacity: String(resource?.capacity ?? 1),
    floorId: resource?.floorId ?? floors[0]?.value ?? '', amenityIds: resource?.amenities.map(amenity => amenity.id) ?? [], isActive: resource?.isActive ?? true,
  } })
  const save = useMutation({ mutationFn: (fields: Fields) => saveAdminRecord('resources', resource?.id,
    { ...fields, type: Number(fields.type), capacity: Number(fields.capacity) }), onSuccess: onSaved })
  return <form className="wbp-panel wbp-auth-panel p-3 p-md-4 mb-3" noValidate onSubmit={handleSubmit(fields => {
    const valid = validateForm(resourceSchema, fields, setError)
    if (valid && !save.isPending) save.mutate(valid)
  })}>
    <h2 className="h5">{resource ? 'Edit resource' : 'Add resource'}</h2>
    {save.isError && <ErrorState message={errorMessage(save.error)} />}
    <AdminField id="resource-name" focus label="Resource name" registration={register('name')} error={errors.name?.message} />
    <AdminField id="resource-type" label="Resource type" registration={register('type')} options={resourceTypes} error={errors.type?.message} />
    <AdminField id="resource-capacity" label="Capacity" type="number" registration={register('capacity')} error={errors.capacity?.message} />
    <AdminField id="resource-floor" label="Floor" registration={register('floorId')} error={errors.floorId?.message}
      options={floors} />
    <fieldset className="mb-3">
      <legend className="h6">Amenities</legend>
      {amenities.length === 0 && <p className="small">No amenities are configured.</p>}
      <div className="d-flex flex-wrap gap-3">{amenities.map(amenity => (
        <label key={amenity.id} className="form-check-label">
          <input className="form-check-input me-1" type="checkbox" value={amenity.id} {...register('amenityIds')} />{amenity.name}
        </label>
      ))}</div>
    </fieldset>
    <label className="form-check-label mb-3 d-block">
      <input className="form-check-input me-2" type="checkbox" {...register('isActive')} />Active
    </label>
    <div className="d-flex flex-wrap gap-2">
      <button className="btn btn-primary" type="submit" disabled={save.isPending}><WorkspaceIcon name="save" /> Save resource</button>
      <button className="btn btn-outline-secondary" type="button" onClick={onCancel} disabled={save.isPending}><WorkspaceIcon name="close" /> Cancel</button>
    </div>
  </form>
}
