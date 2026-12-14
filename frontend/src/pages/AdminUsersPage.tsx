import { WorkspaceIcon } from '../components/WorkspaceIcon'
﻿import { useState } from 'react'
import { AdminUserForm, TeamForm } from '../components/AdminCreationForms'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { AdminSearch, AdminTable } from '../components/AdminUi'
import { PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { refreshAdminData } from '../hooks/adminQueries'
import { getAdminItems, getAdminPage, setTeamManager, setUserRole, setUserTeam } from '../services/adminApi'
import type { AdminUser, Team } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'
import type { Role } from '../types/auth'

const roles: Role[] = ['Employee', 'Manager', 'Admin']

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
  const client = useQueryClient()
  const people = useQuery({ queryKey: ['admin', 'users', page, search, role, teamId],
    queryFn: ({ signal }) => getAdminPage('users', { page, search, role, teamId }, signal) })
  const teamOptions = useQuery({ queryKey: ['admin', 'team-options'], queryFn: ({ signal }) => getAdminItems('teams', {}, signal) })
  const teams = useQuery({ queryKey: ['admin', 'teams', teamPage, teamSearch],
    queryFn: ({ signal }) => getAdminPage('teams', { page: teamPage, search: teamSearch }, signal) })

  function updated(message: string) {
    setNotice(message)
    setCreating(undefined)
    setUser(undefined)
    setTeam(undefined)
    refreshAdminData(client)
  }

  function openCreation(kind: 'user' | 'team') {
    setUser(undefined)
    setTeam(undefined)
    setNotice('')
    setCreating(kind)
  }

  return <>
    <PageHeading title="Users and teams" />
    {notice && <p className="alert alert-success" role="status">{notice}</p>}
    {teamOptions.isError && <ErrorState message={errorMessage(teamOptions.error)} retry={() => { void teamOptions.refetch() }} />}
    {user && teamOptions.isPending && <LoadingState message="Loading team options..." />}
    {user && teamOptions.data && <UserAssignments key={user.id} user={user} teams={teamOptions.data} close={() => setUser(undefined)} updated={updated} />}
    {team && <ManagerAssignment key={team.id} team={team} close={() => setTeam(undefined)} updated={updated} />}

    <section className="mb-4" aria-label="User administration">
      <div className="d-flex justify-content-between align-items-center gap-2 mb-2">
        <h2 className="h5 mb-0">Users</h2>
        <button className="btn btn-primary" type="button" onClick={() => openCreation('user')}><WorkspaceIcon name="addUser" /> Add user</button>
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
        {people.data.items.length ? <AdminTable headings={['User', 'Roles', 'Team', 'Actions']} label="Users">
          {people.data.items.map(person => <tr key={person.id}>
            <th scope="row" className="text-break">{person.fullName}<div className="small fw-normal">{person.email}</div></th>
            <td>{person.roles.join(', ') || 'No role'}</td>
            <td>{person.teamId ? teamOptions.data?.find(option => option.id === person.teamId)?.name ?? 'Team unavailable' : 'None'}</td>
            <td><button className="btn btn-sm btn-outline-primary" aria-label={`Manage ${person.fullName}`}
              onClick={() => { setUser(person); setTeam(undefined); setCreating(undefined); setNotice('') }}><WorkspaceIcon name="settings" /> Manage</button></td>
          </tr>)}
        </AdminTable> : <EmptyState title="No matching users" />}
        <Pagination result={people.data} changePage={setPage} label="User pages" />
      </>}
    </section>

    <section aria-label="Team administration">
      <div className="d-flex justify-content-between align-items-center gap-2 mb-2">
        <h2 className="h5 mb-0">Teams</h2>
        <button className="btn btn-primary" type="button" onClick={() => openCreation('team')}><WorkspaceIcon name="add" /> Add team</button>
      </div>
      {creating === 'team' && <TeamForm close={() => setCreating(undefined)} onSaved={() => updated('Team added.')} />}
      <AdminSearch label="Search teams" value={teamSearch} onChange={value => { setTeamSearch(value); setTeamPage(1) }} />
      {teams.isPending && <LoadingState />}
      {teams.isError && <ErrorState message={errorMessage(teams.error)} retry={() => { void teams.refetch() }} />}
      {teams.data && <>
        {teams.data.items.length ? <AdminTable headings={['Team', 'Manager assignment', 'Actions']} label="Teams">
          {teams.data.items.map(option => <tr key={option.id}><th scope="row">{option.name}</th>
            <td>{option.managerId ? 'Assigned' : 'Unassigned'}</td>
            <td><button className="btn btn-sm btn-outline-primary" onClick={() => { setTeam(option); setUser(undefined); setCreating(undefined); setNotice('') }}>
              <WorkspaceIcon name="users" /> Manage manager<span className="visually-hidden"> for {option.name}</span>
            </button></td>
          </tr>)}
        </AdminTable> : <EmptyState title="No matching teams" />}
        <Pagination result={teams.data} changePage={setTeamPage} label="Team pages" />
      </>}
    </section>
  </>
}

function UserAssignments({ user, teams, close, updated }: {
  user: AdminUser; teams: Team[]; close: () => void; updated: (message: string) => void
}) {
  const [role, setRole] = useState<Role>(user.roles[0] ?? 'Employee')
  const [teamId, setTeamId] = useState(user.teamId ?? '')
  const [confirmRole, setConfirmRole] = useState(false)
  const save = useMutation({
    mutationFn: (kind: 'role' | 'team') => {
      if (kind === 'team') return setUserTeam(user.id, teamId || null)
      return setUserRole(user.id, role)
    },
    onSuccess: (_, kind) => updated(kind === 'role' ? 'Role updated.' : 'Team assignment updated.'),
  })

  return <section className="wbp-panel wbp-auth-panel p-3 mb-4" aria-label="Manage user">
    <h2 className="h5">Manage {user.fullName}</h2>
    {save.isError && <ErrorState message={errorMessage(save.error)} />}
    <div className="mb-3">
      <label className="form-label" htmlFor="new-user-role">New role</label>
      <select autoFocus id="new-user-role" className="form-select mb-2" value={role} disabled={save.isPending}
        onChange={event => { setRole(event.target.value as Role); setConfirmRole(false); save.reset() }}>
        {roles.map(option => <option key={option}>{option}</option>)}
      </select>
      {confirmRole ? <div className="border rounded p-3">
        <p>Change {user.fullName}'s role to {role}? Their current sessions will end.</p>
        <div className="d-flex flex-wrap gap-2">
          <button className="btn btn-primary" disabled={save.isPending} onClick={() => save.mutate('role')}>Confirm role change</button>
          <button className="btn btn-outline-secondary" disabled={save.isPending} onClick={() => setConfirmRole(false)}>Keep current role</button>
        </div>
      </div> : <button className="btn btn-outline-primary"
        disabled={save.isPending || (user.roles.length === 1 && user.roles[0] === role)}
        onClick={() => { save.reset(); setConfirmRole(true) }}>Review role change</button>}
    </div>
    <label className="form-label" htmlFor="new-user-team">New team</label>
    <select id="new-user-team" className="form-select mb-2" value={teamId} disabled={save.isPending}
      onChange={event => setTeamId(event.target.value)}>
      <option value="">No team</option>
      {teams.map(team => <option value={team.id} key={team.id}>{team.name}</option>)}
    </select>
    <div className="d-flex flex-wrap gap-2">
      <button className="btn btn-outline-primary" disabled={save.isPending || confirmRole || teamId === (user.teamId ?? '')}
        onClick={() => save.mutate('team')}>Save team assignment</button>
      <button className="btn btn-outline-secondary" disabled={save.isPending} onClick={close}>Close</button>
    </div>
  </section>
}

function ManagerAssignment({ team, close, updated }: { team: Team; close: () => void; updated: (message: string) => void }) {
  const [managerId, setManagerId] = useState(team.managerId ?? '')
  const candidates = useQuery({ queryKey: ['admin', 'manager-options', team.id],
    queryFn: ({ signal }) => getAdminItems('users', { teamId: team.id, role: 'Manager' }, signal) })
  const save = useMutation({ mutationFn: () => setTeamManager(team.id, managerId || null),
    onSuccess: () => updated('Team manager updated.') })
  return <section className="wbp-panel wbp-auth-panel p-3 mb-4" aria-label="Manage team manager">
    <h2 className="h5">Manager for {team.name}</h2>
    {candidates.isPending && <LoadingState message="Loading eligible managers..." />}
    {candidates.isError && <ErrorState message={errorMessage(candidates.error)} retry={() => { void candidates.refetch() }} />}
    {save.isError && <ErrorState message={errorMessage(save.error)} />}
    {candidates.data && <>
      <label className="form-label" htmlFor="team-manager">Team manager</label>
      <select autoFocus id="team-manager" className="form-select mb-2" value={managerId} disabled={save.isPending}
        onChange={event => setManagerId(event.target.value)}>
        <option value="">No manager</option>
        {candidates.data.map(candidate => <option value={candidate.id} key={candidate.id}>{candidate.fullName}</option>)}
      </select>
      {!candidates.data.length && <p className="text-body-secondary small">Assign someone with the Manager role to this team first.</p>}
    </>}
    <div className="d-flex flex-wrap gap-2">
      <button className="btn btn-primary" disabled={!candidates.data || save.isPending || managerId === (team.managerId ?? '')}
        onClick={() => save.mutate()}>Save manager</button>
      <button className="btn btn-outline-secondary" disabled={save.isPending} onClick={close}>Close</button>
    </div>
  </section>
}
