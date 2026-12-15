import { WorkspaceIcon } from '../components/WorkspaceIcon'
﻿import { useState } from 'react'
import { useLocation, useSearchParams } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { AdminField, AdminSearch, AdminTable, wholeNumber } from '../components/AdminUi'
import { validateForm } from '../components/AuthForm'
import { PageHeading } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { refreshAdminData } from '../hooks/adminQueries'
import { deleteAdminRecord, getAdminItems, saveAdminRecord, setResourceActive } from '../services/adminApi'
import type { AdminResource } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'
import type { CatalogItem } from '../types/bookings'

const resourceTypes = [{ value: '1', label: 'Room' }, { value: '2', label: 'Desk' }]
const initialFilters = { search: '', officeId: '', type: '1', isActive: 'true' }

export function AdminResourcesPage() {
  const client = useQueryClient()
  const [searchParams] = useSearchParams()
  const initialStatus = searchParams.get('isActive')
  const [filters, setFilters] = useState(() => initialStatus === 'true' || initialStatus === 'false'
    ? { ...initialFilters, isActive: initialStatus, type: '' } : initialFilters)
  const location = useLocation()
  const [editing, setEditing] = useState<AdminResource | 'new' | undefined>(location.state?.create === true ? 'new' : undefined)
  const [notice, setNotice] = useState('')
  const resources = useQuery({ queryKey: ['admin', 'resources', filters],
    queryFn: ({ signal }) => getAdminItems('resources', filters, signal) })
  const offices = useQuery({ queryKey: ['admin', 'office-options'], queryFn: ({ signal }) => getAdminItems('offices', {}, signal) })
  const floors = useQuery({ queryKey: ['admin', 'floor-options'], queryFn: ({ signal }) => getAdminItems('floors', {}, signal) })
  const amenities = useQuery({ queryKey: ['admin', 'amenity-options'], queryFn: ({ signal }) => getAdminItems('amenities', {}, signal) })
  const changeStatus = useMutation({
    mutationFn: (resource: AdminResource) => setResourceActive(resource.id, !resource.isActive),
    onSuccess: (_, resource) => {
      setNotice('')
      setEditing(current => current !== 'new' && current?.id === resource.id ? undefined : current)
      refreshAdminData(client)
    },
  })
  const officeNames = new Map(offices.data?.map(office => [office.id, office.name]))
  const floorOptions = floors.data?.map(floor => ({ value: floor.id, label: `${officeNames.get(floor.officeId) ?? 'Office'} - Floor ${floor.floorNumber}` })) ?? []
  const lookupError = offices.error ?? floors.error ?? amenities.error

  function filter(name: keyof typeof initialFilters, value: string) {
    setFilters(current => ({ ...current, [name]: value }))
  }

  const options = [
    { key: 'officeId', label: 'Office', all: 'All offices', values: (offices.data ?? []).map(office => ({ value: office.id, label: office.name })) },
    { key: 'type', label: 'Resource type', all: null, values: resourceTypes },
    { key: 'isActive', label: 'Active status', all: null, values: [{ value: 'true', label: 'Active' }, { value: 'false', label: 'Inactive' }] },
  ] as const

  const desks = resources.data?.filter(resource => resource.type === 2) ?? []
  const floorNumbers = new Map(floors.data?.map(floor => [floor.id, floor.floorNumber]))
  const rooms = (resources.data ?? []).filter(resource => resource.type === 1).sort((first, second) =>
    (officeNames.get(first.officeId) ?? first.officeId).localeCompare(officeNames.get(second.officeId) ?? second.officeId) ||
    (floorNumbers.get(first.floorId) ?? 0) - (floorNumbers.get(second.floorId) ?? 0) ||
    first.name.localeCompare(second.name))
  const deskOffices = [...new Set(desks.map(desk => desk.officeId))].sort((first, second) =>
    (officeNames.get(first) ?? first).localeCompare(officeNames.get(second) ?? second))

  function renderResourceTable(items: AdminResource[], label: string, isDeskTable = false) {
    return (
      <AdminTable headings={isDeskTable ? ['Desk', 'Amenities', 'Status', 'Actions'] : ['Room', 'Location', 'Capacity', 'Amenities', 'Status', 'Actions']} label={label}>
        {items.map(resource => <tr key={resource.id}>
          <th scope="row" className="text-break">
            {resource.name}
            {isDeskTable && resource.capacity !== 1 && <div className="fw-normal small">Capacity {resource.capacity}</div>}
          </th>
          {!isDeskTable && <>
            <td>{floorOptions.find(floor => floor.value === resource.floorId)?.label ?? officeNames.get(resource.officeId)}</td>
            <td>{resource.capacity}</td>
          </>}
          <td>{resource.amenities.map(amenity => amenity.name).join(', ') || '—'}</td>
          <td><span className={`badge ${resource.isActive ? 'text-bg-success' : 'text-bg-secondary'}`}>{resource.isActive ? 'Active' : 'Inactive'}</span></td>
          <td><div className="d-flex flex-wrap gap-1">
            <button className="btn btn-sm btn-outline-primary" aria-label={`Edit ${resource.name}`}
              onClick={() => { setEditing(resource); setNotice('') }}><WorkspaceIcon name="edit" /> Edit</button>
            <button className="btn btn-sm btn-outline-secondary" disabled={changeStatus.isPending}
              onClick={() => changeStatus.mutate(resource)}>
              {resource.isActive ? 'Deactivate' : 'Activate'}
            </button>
          </div></td>
        </tr>)}
      </AdminTable>
    )
  }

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
        floors={floorOptions} amenities={amenities.data} isChangingStatus={changeStatus.isPending}
        onCancel={() => setEditing(undefined)} onSaved={showNotice => {
          setEditing(undefined); setNotice(showNotice ? 'Resource saved.' : ''); refreshAdminData(client)
        }} />
    ) : <EmptyState title="Create a floor first">A resource must belong to a floor.</EmptyState>)}
    <div className="row row-cols-1 row-cols-sm-2 row-cols-lg-4 g-2 mb-3">
      <div className="col"><AdminSearch label="Search resources" value={filters.search}
        onChange={value => filter('search', value)} /></div>
      {options.map(option => <div key={option.key} className="col">
        <label className="form-label d-block">{option.label}
          <select className="form-select" value={filters[option.key]} onChange={event => filter(option.key, event.target.value)}>
            {option.all && <option value="">{option.all}</option>}
            {option.key === 'type' && !filters.type && <option value="" disabled hidden>All resource types</option>}
            {option.values.map(value => <option key={value.value} value={value.value}>{value.label}</option>)}
          </select>
        </label>
      </div>)}
    </div>
    {resources.isPending && <LoadingState />}
    {resources.isError && <ErrorState message={errorMessage(resources.error)} retry={() => { void resources.refetch() }} />}
    {resources.data?.length === 0 && <EmptyState title="No matching resources" />}
    {deskOffices.length > 0 && (
      <div className="row row-cols-1 row-cols-lg-2 g-3 mb-3">
        {deskOffices.map(officeId => {
          const officeName = officeNames.get(officeId) ?? 'Office unavailable'
          const officeDesks = desks.filter(desk => desk.officeId === officeId)
          const floorIds = [...new Set(officeDesks.map(desk => desk.floorId))]
            .sort((first, second) => (floorNumbers.get(first) ?? 0) - (floorNumbers.get(second) ?? 0))
          return (
            <section className="col" key={officeId}>
              <h2 className="h5">{officeName}</h2>
              {floorIds.map(floorId => {
                const floorNumber = floorNumbers.get(floorId)
                const heading = floorNumber === undefined ? 'Floor unavailable' : `Floor ${floorNumber}`
                return (
                  <div className="mb-3" key={floorId}>
                    <h3 className="h6">{heading}</h3>
                    {renderResourceTable(officeDesks.filter(desk => desk.floorId === floorId), `${officeName} ${heading} desks`, true)}
                  </div>
                )
              })}
            </section>
          )
        })}
      </div>
    )}
    {rooms.length > 0 && renderResourceTable(rooms, 'Resources')}
    <div className="d-flex flex-wrap gap-2 mt-3" role="group" aria-label="Resource type shortcuts">
      <button className="btn wbp-resource-type-toggle" type="button" aria-pressed={filters.type === '2'}
        onClick={() => filter('type', '2')}>Desks</button>
      <button className="btn wbp-resource-type-toggle" type="button" aria-pressed={filters.type === '1'}
        onClick={() => filter('type', '1')}>Rooms</button>
    </div>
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

function ResourceForm({ resource, floors, amenities, isChangingStatus, onSaved, onCancel }: {
  resource?: AdminResource; floors: { value: string; label: string }[]; amenities: CatalogItem[]
  isChangingStatus: boolean; onSaved: (showNotice: boolean) => void; onCancel: () => void
}) {
  type Fields = z.infer<typeof resourceSchema>
  const { register, handleSubmit, setError, formState: { errors } } = useForm<Fields>({ defaultValues: {
    name: resource?.name ?? '', type: resource?.type === 2 ? '2' : '1', capacity: String(resource?.capacity ?? 1),
    floorId: resource?.floorId ?? floors[0]?.value ?? '', amenityIds: resource?.amenities.map(amenity => amenity.id) ?? [], isActive: resource?.isActive ?? true,
  } })
  const save = useMutation({ mutationFn: (fields: Fields) => saveAdminRecord('resources', resource?.id,
    { ...fields, type: Number(fields.type), capacity: Number(fields.capacity) }), onSuccess: (_, fields) => {
    const statusChanged = resource && resource.isActive !== fields.isActive
    const amenityRemoved = resource?.amenities.some(amenity => !fields.amenityIds.includes(amenity.id))
    onSaved(!statusChanged && !amenityRemoved)
  } })
  const remove = useMutation({ mutationFn: (resourceId: string) => deleteAdminRecord('resources', resourceId),
    onSuccess: () => onSaved(false) })
  const isSubmitting = save.isPending || remove.isPending || isChangingStatus
  return <form className="wbp-panel wbp-auth-panel p-3 p-md-4 mb-3" noValidate onSubmit={handleSubmit(fields => {
    const valid = validateForm(resourceSchema, fields, setError)
    if (valid && !isSubmitting) save.mutate(valid)
  })}>
    <h2 className="h5">{resource ? 'Edit resource' : 'Add resource'}</h2>
    {save.isError && <ErrorState message={errorMessage(save.error)} />}
    {remove.isError && <ErrorState message={errorMessage(remove.error)} />}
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
      <button className="btn btn-primary" type="submit" disabled={isSubmitting}><WorkspaceIcon name="save" /> Save resource</button>
      <button className="btn btn-outline-secondary" type="button" onClick={onCancel} disabled={isSubmitting}><WorkspaceIcon name="close" /> Cancel</button>
      {resource && <button className="btn btn-outline-danger" type="button" disabled={isSubmitting}
        onClick={() => {
          if (window.confirm(`Permanently delete ${resource.name}?`)) remove.mutate(resource.id)
        }}>Delete {resource.type === 2 ? 'desk' : 'room'}</button>}
    </div>
  </form>
}
