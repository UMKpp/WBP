import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { useState } from 'react'
import { AdminUserForm, AdminUserProfileFields } from '../components/AdminCreationForms'
import { useForm } from 'react-hook-form'
import { userProfileSchema } from '../auth/formSchemas'
import { validateForm } from '../components/AuthForm'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AdminSearch, AdminTable } from '../components/AdminUi'
import { PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { refreshAdminData } from '../hooks/adminQueries'
import { deleteUser, getAdminPage, setUserRole, updateUserProfile } from '../services/adminApi'
import type { AdminUser } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'
import type { Role } from '../types/auth'

const roles: Role[] = ['Employee', 'Manager', 'Admin']

type UserProfile = { fullName: string; email: string }

export function AdminUsersPage() {
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const [role, setRole] = useState('')
  const [user, setUser] = useState<AdminUser>()
  const [notice, setNotice] = useState('')
  const [creating, setCreating] = useState(false)
  const [removal, setRemoval] = useState<AdminUser>()
  const client = useQueryClient()
  const people = useQuery({ queryKey: ['admin', 'users', page, search, role],
    queryFn: ({ signal }) => getAdminPage('users', { page, search, role }, signal) })
  const removeUser = useMutation({
    mutationFn: deleteUser,
    onSuccess: () => {
      if (page > 1 && people.data?.items.length === 1) setPage(page - 1)
      updated()
    },
  })

  function openRemoval(person: AdminUser) {
    setUser(undefined)
    setCreating(false)
    setNotice('')
    removeUser.reset()
    setRemoval(person)
  }

  function updated(message = '') {
    setNotice(message)
    setRemoval(undefined)
    setCreating(false)
    setUser(undefined)
    refreshAdminData(client)
  }

  function openCreation() {
    setUser(undefined)
    setNotice('')
    setRemoval(undefined)
    setCreating(true)
  }

  return <>
    <PageHeading title="Users" />
    {notice && <p className="alert alert-success" role="status">{notice}</p>}
    {user && <UserEditor key={user.id} user={user}
      close={() => setUser(undefined)} updated={updated} onRemove={() => openRemoval(user)} />}
    {removal && (
      <section className="wbp-panel p-3 mb-4" aria-label="Confirm removal">
        <p>Permanently delete the account for {removal.fullName}?</p>
        {removeUser.isError && <ErrorState message={errorMessage(removeUser.error)} />}
        <div className="d-flex flex-wrap gap-2">
          <button className="btn btn-danger" type="button" disabled={removeUser.isPending}
            onClick={() => removeUser.mutate(removal.id)}>
            Delete user
          </button>
          <button className="btn btn-outline-secondary" type="button" disabled={removeUser.isPending}
            onClick={() => { setRemoval(undefined); removeUser.reset() }}>Cancel</button>
        </div>
      </section>
    )}

    <section className="mb-4" aria-label="User administration">
      <div className="d-flex justify-content-between align-items-center gap-2 mb-2">
        <button className="btn btn-primary" type="button" disabled={removeUser.isPending} onClick={openCreation}><WorkspaceIcon name="addUser" /> Add user</button>
      </div>
      {creating && <AdminUserForm close={() => setCreating(false)} onSaved={() => updated('User added.')} />}
      <div className="d-flex flex-wrap gap-2">
        <AdminSearch label="Search users" value={search} onChange={value => { setSearch(value); setPage(1) }} />
        <label className="form-label">Role
          <select className="form-select" value={role} onChange={event => { setRole(event.target.value); setPage(1) }}>
            <option value="">All roles</option>{roles.map(option => <option key={option}>{option}</option>)}
          </select>
        </label>
      </div>
      {people.isPending && <LoadingState />}
      {people.isError && <ErrorState message={errorMessage(people.error)} retry={() => { void people.refetch() }} />}
      {people.data && <>
        {people.data.items.length ? <AdminTable headings={['User name', 'Role', 'Actions']} label="Users">
          {people.data.items.map(person => <tr key={person.id}>
            <th scope="row" className="text-break">{person.fullName}</th>
            <td>{person.roles.join(', ') || 'No role'}</td>
            <td><div className="d-flex flex-wrap gap-1">
              <button className="btn btn-sm btn-outline-primary" aria-label={`Manage ${person.fullName}`} disabled={removeUser.isPending}
                onClick={() => { setUser(person); setCreating(false); setRemoval(undefined); setNotice('') }}>
                <WorkspaceIcon name="settings" /> Manage
              </button>
            </div></td>
          </tr>)}
        </AdminTable> : <EmptyState title="No matching users" />}
        <Pagination result={people.data} changePage={setPage} label="User pages" />
      </>}
    </section>

  </>
}

function UserEditor({ user, close, updated, onRemove }: {
  user: AdminUser; close: () => void; updated: (message?: string) => void; onRemove: () => void
}) {
  const client = useQueryClient()
  const assignedRole = user.roles[0] ?? 'Employee'
  const [role, setRole] = useState<Role>(assignedRole)
  const [savedProfile, setSavedProfile] = useState({ fullName: user.fullName, email: user.email ?? '' })
  const { register, handleSubmit, setError, formState: { errors } } = useForm<UserProfile>({ defaultValues: savedProfile })
  const roleChanged = role !== assignedRole
  const save = useMutation({
    mutationFn: async (profile: UserProfile) => {
      const savedFields: string[] = []
      try {
        if (profile.fullName !== savedProfile.fullName || profile.email !== savedProfile.email) {
          await updateUserProfile(user.id, profile)
          setSavedProfile(profile)
          savedFields.push('name and email')
        }
        // Save the role last because it can revoke the signed-in administrator's session.
        if (roleChanged) await setUserRole(user.id, role)
      } catch (error) {
        if (savedFields.length) refreshAdminData(client)
        const savedMessage = savedFields.length ? `Saved ${savedFields.join(' and ')}. ` : ''
        throw new Error(`${savedMessage}${errorMessage(error)}`)
      }
    },
    onSuccess: () => updated('User updated.'),
  })

  return <form className="wbp-panel wbp-auth-panel p-3 mb-3" aria-label="Manage user" noValidate onSubmit={handleSubmit(fields => {
    const profile = validateForm(userProfileSchema, fields, setError)
    if (profile && !save.isPending) save.mutate(profile)
  })}>
    <h2 className="h5">Manage {user.fullName}</h2>
    {save.isError && <ErrorState message={save.error.message} />}
    <fieldset disabled={save.isPending}>
      <AdminUserProfileFields fullName={register('fullName')} email={register('email')}
        nameError={errors.fullName?.message} emailError={errors.email?.message} />
      <div className="mb-3">
        <label className="form-label" htmlFor="new-user-role">Assigned role</label>
        <select autoFocus id="new-user-role" className="form-select mb-2" value={role}
          onChange={event => setRole(event.target.value as Role)}>
          {roles.map(option => <option key={option}>{option}</option>)}
        </select>
      </div>
    </fieldset>
    <div className="d-flex flex-wrap gap-2">
      <button className="btn btn-primary" type="submit" disabled={save.isPending}><WorkspaceIcon name="save" /> Save user</button>
      <button className="btn btn-outline-danger" type="button" disabled={save.isPending} onClick={onRemove}>Delete user</button>
      <button className="btn btn-outline-secondary" type="button" disabled={save.isPending} onClick={close}>Close</button>
    </div>
  </form>
}
