import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { useState } from 'react'
import { AdminUserForm, AdminUserProfileFields, TeamForm } from '../components/AdminCreationForms'
import { useForm } from 'react-hook-form'
import { userProfileSchema } from '../auth/formSchemas'
import { validateForm } from '../components/AuthForm'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AdminSearch, AdminTable } from '../components/AdminUi'
import { PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { refreshAdminData } from '../hooks/adminQueries'
import { deleteTeam, deleteUser, getAdminItems, getAdminPage, setTeamManager, setUserRole, setUserTeam, updateUserProfile } from '../services/adminApi'
import type { AdminUser, Team } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'
import type { Role } from '../types/auth'
import type { Page } from '../types/bookings'

const roles: Role[] = ['Employee', 'Manager', 'Admin']

type Removal = { kind: 'user' | 'team'; id: string; name: string }
type UserProfile = { fullName: string; email: string }

function shortManagerName(fullName: string) {
  const names = fullName.trim().split(/\s+/)
  return names.length === 1 ? names[0] : `${names[0]} ${names[names.length - 1].charAt(0)}.`
}

export function AdminUsersPage() {
  const [page, setPage] = useState(1)
  const [teamPage, setTeamPage] = useState(1)
  const [search, setSearch] = useState('')
  const [teamSearch, setTeamSearch] = useState('')
  const [role, setRole] = useState('')
  const [teamId, setTeamId] = useState('')
  const [user, setUser] = useState<AdminUser>()
  const [team, setTeam] = useState<Team>()
  const [notice, setNotice] = useState('')
  const [creating, setCreating] = useState<'user' | 'team'>()
  const [removal, setRemoval] = useState<Removal>()
  const client = useQueryClient()
  const people = useQuery({ queryKey: ['admin', 'users', page, search, role, teamId],
    queryFn: ({ signal }) => getAdminPage('users', { page, search, role, teamId }, signal) })
  const teamOptions = useQuery({ queryKey: ['admin', 'team-options'], queryFn: ({ signal }) => getAdminItems('teams', {}, signal) })
  const teams = useQuery({ queryKey: ['admin', 'teams', teamPage, teamSearch],
    queryFn: async ({ signal }) => {
      const result = await getAdminPage('teams', { page: teamPage, search: teamSearch }, signal)
      if (!result.items.some(option => option.managerId && !option.managerFullName)) return result

      const managers = await getAdminItems('users', { role: 'Manager' }, signal)
      const managerNames = new Map(managers.map(manager => [manager.id, manager.fullName]))
      return { ...result, items: result.items.map(option => ({
        ...option,
        managerFullName: option.managerFullName ?? managerNames.get(option.managerId ?? '') ?? null,
      })) }
    } })

  const removeAssignment = useMutation({
    mutationFn: (assignment: Removal) => assignment.kind === 'user'
      ? deleteUser(assignment.id)
      : deleteTeam(assignment.id),
    onSuccess: (_, assignment) => {
      if (assignment.kind === 'user' && page > 1 && people.data?.items.length === 1) setPage(page - 1)
      if (assignment.kind === 'team' && teamPage > 1 && teams.data?.items.length === 1) setTeamPage(teamPage - 1)
      updated(assignment.kind === 'user' ? 'User deleted.' : 'Team deleted.')
    },
  })

  function openRemoval(assignment: Removal) {
    setUser(undefined)
    setTeam(undefined)
    setCreating(undefined)
    setNotice('')
    removeAssignment.reset()
    setRemoval(assignment)
  }

  function updated(message: string) {
    setNotice(message)
    setRemoval(undefined)
    setCreating(undefined)
    setUser(undefined)
    setTeam(undefined)
    refreshAdminData(client)
  }

  function openCreation(kind: 'user' | 'team') {
    setUser(undefined)
    setTeam(undefined)
    setNotice('')
    setRemoval(undefined)
    setCreating(kind)
  }

  return <>
    <PageHeading title="Users and teams" />
    {notice && <p className="alert alert-success" role="status">{notice}</p>}
    {teamOptions.isError && <ErrorState message={errorMessage(teamOptions.error)} retry={() => { void teamOptions.refetch() }} />}
    {user && teamOptions.isPending && <LoadingState message="Loading team options..." />}
    {user && teamOptions.data && <UserAssignments key={user.id} user={user} teams={teamOptions.data}
      close={() => setUser(undefined)} updated={updated}
      onRemove={() => openRemoval({ kind: 'user', id: user.id, name: user.fullName })} />}
    {team && <ManagerAssignment key={team.id} team={team} close={() => setTeam(undefined)} updated={updated}
      onRemove={() => openRemoval({ kind: 'team', id: team.id, name: team.name })} />}
    {removal && (
      <section className="wbp-panel p-3 mb-4" aria-label="Confirm removal">
        <p>{removal.kind === 'user'
          ? `Permanently delete the account for ${removal.name}?`
          : `Permanently delete the ${removal.name} team?`}</p>
        {removeAssignment.isError && <ErrorState message={errorMessage(removeAssignment.error)} />}
        <div className="d-flex flex-wrap gap-2">
          <button className="btn btn-danger" type="button" disabled={removeAssignment.isPending}
            onClick={() => removeAssignment.mutate(removal)}>
            {removal.kind === 'user' ? 'Delete user' : 'Delete team'}
          </button>
          <button className="btn btn-outline-secondary" type="button" disabled={removeAssignment.isPending}
            onClick={() => { setRemoval(undefined); removeAssignment.reset() }}>Cancel</button>
        </div>
      </section>
    )}

    <section className="mb-4" aria-label="User administration">
      <div className="d-flex justify-content-between align-items-center gap-2 mb-2">
        <h2 className="h5 mb-0">Users</h2>
        <button className="btn btn-primary" type="button" disabled={removeAssignment.isPending} onClick={() => openCreation('user')}><WorkspaceIcon name="addUser" /> Add user</button>
      </div>
      {creating === 'user' && <AdminUserForm close={() => setCreating(undefined)} onSaved={() => updated('User added.')} />}
      <div className="d-flex flex-wrap gap-2">
        <AdminSearch label="Search users" value={search} onChange={value => { setSearch(value); setPage(1) }} />
        <label className="form-label">Role
          <select className="form-select" value={role} onChange={event => { setRole(event.target.value); setPage(1) }}>
            <option value="">All roles</option>{roles.map(option => <option key={option}>{option}</option>)}
          </select>
        </label>
        <label className="form-label">Team
          <select className="form-select" value={teamId} onChange={event => { setTeamId(event.target.value); setPage(1) }}>
            <option value="">All teams</option>
            {teamOptions.data?.map(option => <option key={option.id} value={option.id}>{option.name}</option>)}
          </select>
        </label>
      </div>
      {people.isPending && <LoadingState />}
      {people.isError && <ErrorState message={errorMessage(people.error)} retry={() => { void people.refetch() }} />}
      {people.data && <>
        {people.data.items.length ? <AdminTable headings={['User name', 'Role', 'Team', 'Actions']} label="Users">
          {people.data.items.map(person => <tr key={person.id}>
            <th scope="row" className="text-break">{person.fullName}</th>
            <td>{person.roles.join(', ') || 'No role'}</td>
            <td>{person.teamId ? teamOptions.data?.find(option => option.id === person.teamId)?.name ?? 'Team unavailable' : 'None'}</td>
            <td><div className="d-flex flex-wrap gap-1">
              <button className="btn btn-sm btn-outline-primary" aria-label={`Manage ${person.fullName}`} disabled={removeAssignment.isPending}
                onClick={() => { setUser(person); setTeam(undefined); setCreating(undefined); setRemoval(undefined); setNotice('') }}>
                <WorkspaceIcon name="settings" /> Manage
              </button>
            </div></td>
          </tr>)}
        </AdminTable> : <EmptyState title="No matching users" />}
        <Pagination result={people.data} changePage={setPage} label="User pages" />
      </>}
    </section>

    <section aria-label="Team administration">
      <div className="d-flex justify-content-between align-items-center gap-2 mb-2">
        <h2 className="h5 mb-0">Teams</h2>
        <button className="btn btn-primary" type="button" disabled={removeAssignment.isPending} onClick={() => openCreation('team')}><WorkspaceIcon name="add" /> Add team</button>
      </div>
      {creating === 'team' && <TeamForm close={() => setCreating(undefined)} onSaved={() => updated('Team added.')} />}
      <AdminSearch label="Search teams" value={teamSearch} onChange={value => { setTeamSearch(value); setTeamPage(1) }} />
      {teams.isPending && <LoadingState />}
      {teams.isError && <ErrorState message={errorMessage(teams.error)} retry={() => { void teams.refetch() }} />}
      {teams.data && <>
        {teams.data.items.length ? <AdminTable headings={['Team', 'Manager', 'Actions']} label="Teams">
          {teams.data.items.map(option => <tr key={option.id}><th scope="row">{option.name}</th>
            <td>{option.managerFullName ? shortManagerName(option.managerFullName) : option.managerId ? 'Manager unavailable' : 'Unassigned'}</td>
            <td><div className="d-flex flex-wrap gap-1">
              <button className="btn btn-sm btn-outline-primary" disabled={removeAssignment.isPending}
                onClick={() => { setTeam(option); setUser(undefined); setCreating(undefined); setRemoval(undefined); setNotice('') }}>
                <WorkspaceIcon name="users" /> Manage<span className="visually-hidden"> for {option.name}</span>
              </button>
            </div></td>
          </tr>)}
        </AdminTable> : <EmptyState title="No matching teams" />}
        <Pagination result={teams.data} changePage={setTeamPage} label="Team pages" />
      </>}
    </section>
  </>
}

function UserAssignments({ user, teams, close, updated, onRemove }: {
  user: AdminUser; teams: Team[]; close: () => void; updated: (message: string) => void; onRemove: () => void
}) {
  const client = useQueryClient()
  const assignedRole = user.roles[0] ?? 'Employee'
  const [role, setRole] = useState<Role>(assignedRole)
  const [savedTeamId, setSavedTeamId] = useState(user.teamId ?? '')
  const [teamId, setTeamId] = useState(savedTeamId)
  const [savedProfile, setSavedProfile] = useState({ fullName: user.fullName, email: user.email ?? '' })
  const { register, handleSubmit, setError, formState: { errors } } = useForm<UserProfile>({ defaultValues: savedProfile })
  const roleChanged = role !== assignedRole
  const teamChanged = teamId !== savedTeamId
  const save = useMutation({
    mutationFn: async (profile: UserProfile) => {
      const savedFields: string[] = []
      try {
        if (profile.fullName !== savedProfile.fullName || profile.email !== savedProfile.email) {
          await updateUserProfile(user.id, profile)
          setSavedProfile(profile)
          savedFields.push('name and email')
        }
        if (teamChanged) {
          await setUserTeam(user.id, teamId || null)
          setSavedTeamId(teamId)
          savedFields.push('team assignment')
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
      <label className="form-label" htmlFor="new-user-team">Assigned team</label>
      <select id="new-user-team" className="form-select mb-2" value={teamId}
        onChange={event => setTeamId(event.target.value)}>
        <option value="">No team</option>
        {teams.map(team => <option value={team.id} key={team.id}>{team.name}</option>)}
      </select>
    </fieldset>
    <div className="d-flex flex-wrap gap-2">
      <button className="btn btn-primary" type="submit" disabled={save.isPending}><WorkspaceIcon name="save" /> Save user</button>
      <button className="btn btn-outline-danger" type="button" disabled={save.isPending} onClick={onRemove}>Delete user</button>
      <button className="btn btn-outline-secondary" type="button" disabled={save.isPending} onClick={close}>Close</button>
    </div>
  </form>
}

function ManagerAssignment({ team, close, updated, onRemove }: {
  team: Team; close: () => void; updated: (message: string) => void; onRemove: () => void
}) {
  const client = useQueryClient()
  const [managerId, setManagerId] = useState(team.managerId ?? '')
  const candidates = useQuery({ queryKey: ['admin', 'manager-options', team.id],
    queryFn: async ({ signal }) => {
      const managers = await getAdminItems('users', { role: 'Manager' }, signal)
      return managers.filter(manager => !manager.teamId || manager.teamId === team.id)
    } })
  const save = useMutation({ mutationFn: () => setTeamManager(team.id, managerId || null),
    onSuccess: () => {
      const managerFullName = candidates.data?.find(candidate => candidate.id === managerId)?.fullName ?? null
      client.setQueriesData<Page<Team>>({ queryKey: ['admin', 'teams'] }, result => result && ({
        ...result,
        items: result.items.map(option => option.id === team.id
          ? { ...option, managerId: managerId || null, managerFullName }
          : option),
      }))
      updated('Team manager updated.')
    } })
  return <section className="wbp-panel wbp-auth-panel p-3 mb-4" aria-label="Manage team manager">
    <h2 className="h5">Manager for {team.name}</h2>
    {candidates.isPending && <LoadingState message="Loading eligible managers..." />}
    {candidates.isError && <ErrorState message={errorMessage(candidates.error)} retry={() => { void candidates.refetch() }} />}
    {save.isError && <ErrorState message={errorMessage(save.error)} />}
    {candidates.data && <>
      <label className="form-label" htmlFor="team-manager">Team manager</label>
      <select autoFocus id="team-manager" className="form-select mb-2" value={managerId} disabled={save.isPending}
        onChange={event => setManagerId(event.target.value)}>
        <option value="">Unassigned</option>
        {team.managerId && !candidates.data.some(candidate => candidate.id === team.managerId) &&
          <option value={team.managerId}>{team.managerFullName ?? 'Current manager'}</option>}
        {candidates.data.map(candidate => <option value={candidate.id} key={candidate.id}>{candidate.fullName}</option>)}
      </select>
    </>}
    <div className="d-flex flex-wrap gap-2">
      <button className="btn btn-primary" disabled={!candidates.data || save.isPending || managerId === (team.managerId ?? '')}
        onClick={() => save.mutate()}>Save manager</button>
      <button className="btn btn-outline-secondary" disabled={save.isPending} onClick={close}>Close</button>
      <button className="btn btn-outline-danger" type="button" disabled={save.isPending}
        aria-label={`Delete ${team.name}`} onClick={onRemove}>Remove team</button>
    </div>
  </section>
}
