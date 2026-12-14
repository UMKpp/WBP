import { WorkspaceIcon } from './WorkspaceIcon'
import { useMutation } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { registrationSchema } from '../auth/formSchemas'
import { createAdminUser, createTeam } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'
import { FormField, validateForm } from './AuthForm'
import { ErrorState } from './States'

type FormActions = { close: () => void; onSaved: () => void }

export function AdminUserForm({ close, onSaved }: FormActions) {
  const { register, handleSubmit, setError, formState: { errors } } = useForm<z.input<typeof registrationSchema>>()
  const save = useMutation({ mutationFn: createAdminUser, onSuccess: onSaved })

  return (
    <form className="wbp-panel wbp-auth-panel p-3 mb-3" aria-label="Add user" noValidate onSubmit={handleSubmit(fields => {
      const account = validateForm(registrationSchema, fields, setError)
      if (account) save.mutate({ fullName: account.fullName, email: account.email, password: account.password })
    })}>
      {save.isError && <ErrorState message={errorMessage(save.error)} />}
      <FormField id="add-user-name" label="Full name" autoComplete="name" registration={register('fullName')} error={errors.fullName?.message} />
      <FormField id="add-user-email" label="Email address" type="email" autoComplete="off" registration={register('email')} error={errors.email?.message} />
      <FormField id="add-user-password" label="Password" type="password" autoComplete="new-password"
        registration={register('password')} error={errors.password?.message} />
      <FormField id="add-user-confirm-password" label="Confirm password" type="password" autoComplete="new-password"
        registration={register('confirmPassword')} error={errors.confirmPassword?.message} />
      <button className="btn btn-primary me-2" disabled={save.isPending}><WorkspaceIcon name="save" /> Save user</button>
      <button className="btn btn-outline-secondary" type="button" disabled={save.isPending} onClick={close}><WorkspaceIcon name="close" /> Cancel</button>
    </form>
  )
}

const teamSchema = z.object({ name: z.string().trim().min(1, 'Enter a team name.').max(100, 'Use 100 characters or fewer.') })

export function TeamForm({ close, onSaved }: FormActions) {
  const { register, handleSubmit, setError, formState: { errors } } = useForm<{ name: string }>()
  const save = useMutation({ mutationFn: createTeam, onSuccess: onSaved })

  return (
    <form className="wbp-panel wbp-auth-panel p-3 mb-3" aria-label="Add team" noValidate onSubmit={handleSubmit(fields => {
      const team = validateForm(teamSchema, fields, setError)
      if (team) save.mutate(team.name)
    })}>
      {save.isError && <ErrorState message={errorMessage(save.error)} />}
      <FormField id="add-team-name" label="Team name" autoComplete="off" registration={register('name')} error={errors.name?.message} />
      <button className="btn btn-primary me-2" disabled={save.isPending}><WorkspaceIcon name="save" /> Save team</button>
      <button className="btn btn-outline-secondary" type="button" disabled={save.isPending} onClick={close}><WorkspaceIcon name="close" /> Cancel</button>
    </form>
  )
}
