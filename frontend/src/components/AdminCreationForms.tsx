import { WorkspaceIcon } from './WorkspaceIcon'
import { useMutation } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import type { UseFormRegisterReturn } from 'react-hook-form'
import type { z } from 'zod'
import { registrationSchema } from '../auth/formSchemas'
import { createAdminUser } from '../services/adminApi'
import { errorMessage } from '../services/apiClient'
import { FormField, validateForm } from './AuthForm'
import { ErrorState } from './States'

type FormActions = { close: () => void; onSaved: () => void }

export function AdminUserProfileFields({ fullName, email, nameError, emailError }: {
  fullName: UseFormRegisterReturn; email: UseFormRegisterReturn; nameError?: string; emailError?: string
}) {
  return <>
    <FormField id="admin-user-name" label="Full name" autoComplete="name" registration={fullName} error={nameError} />
    <FormField id="admin-user-email" label="Email address" type="email" autoComplete="off" registration={email} error={emailError} />
  </>
}

export function AdminUserForm({ close, onSaved }: FormActions) {
  const { register, handleSubmit, setError, formState: { errors } } = useForm<z.input<typeof registrationSchema>>()
  const save = useMutation({ mutationFn: createAdminUser, onSuccess: onSaved })

  return (
    <form className="wbp-panel wbp-auth-panel p-3 mb-3" aria-label="Add user" noValidate onSubmit={handleSubmit(fields => {
      const account = validateForm(registrationSchema, fields, setError)
      if (account) save.mutate({ fullName: account.fullName, email: account.email, password: account.password })
    })}>
      {save.isError && <ErrorState message={errorMessage(save.error)} />}
      <AdminUserProfileFields fullName={register('fullName')} email={register('email')}
        nameError={errors.fullName?.message} emailError={errors.email?.message} />
      <FormField id="add-user-password" label="Password" type="password" autoComplete="new-password"
        registration={register('password')} error={errors.password?.message} />
      <FormField id="add-user-confirm-password" label="Confirm password" type="password" autoComplete="new-password"
        registration={register('confirmPassword')} error={errors.confirmPassword?.message} />
      <button className="btn btn-primary me-2" disabled={save.isPending}><WorkspaceIcon name="save" /> Save user</button>
      <button className="btn btn-outline-secondary" type="button" disabled={save.isPending} onClick={close}><WorkspaceIcon name="close" /> Cancel</button>
    </form>
  )
}
