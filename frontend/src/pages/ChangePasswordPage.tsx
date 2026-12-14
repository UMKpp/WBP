import { useForm, useWatch } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { changePasswordSchema } from '../auth/formSchemas'
import { changePassword } from '../auth/session'
import { FormField, validateForm } from '../components/AuthForm'
import { PasswordRequirements } from '../components/PasswordRequirements'
import { ErrorState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import type { ChangePasswordFields } from '../types/auth'

interface PasswordFormFields extends ChangePasswordFields {
  confirmPassword: string
}

export function ChangePasswordPage() {
  const navigate = useNavigate()
  const { control, register, handleSubmit, setError, clearErrors, formState: { errors, isSubmitting } } =
    useForm<PasswordFormFields>({
      defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' },
    })
  const newPassword = useWatch({ control, name: 'newPassword' })

  async function submit(fields: PasswordFormFields) {
    clearErrors()
    const values = validateForm(changePasswordSchema, fields, setError)
    if (!values) return
    try {
      await changePassword({ currentPassword: values.currentPassword, newPassword: values.newPassword })
      navigate('/login', { replace: true, state: { notice: 'Your password was changed. Sign in with your new password.' } })
    } catch (error) {
      setError('root', { message: errorMessage(error) })
    }
  }

  return (
    <>
      <h1 className="h2">Change password</h1>
      <p className="text-body-secondary mb-4">Changing your password signs you out of existing sessions.</p>
      <section className="wbp-panel wbp-auth-panel p-3 p-sm-4">
        {errors.root?.message && <ErrorState message={errors.root.message} />}
        <form noValidate onSubmit={handleSubmit(submit)}>
          <FormField id="current-password" label="Current password" type="password" autoComplete="current-password"
            registration={register('currentPassword')} error={errors.currentPassword?.message} />
          <FormField id="new-password" label="New password" type="password" autoComplete="new-password"
            registration={register('newPassword')} error={errors.newPassword?.message} guidanceId="new-password-rules" />
          <PasswordRequirements password={newPassword} id="new-password-rules" />
          <FormField id="confirm-password" label="Confirm new password" type="password" autoComplete="new-password"
            registration={register('confirmPassword')} error={errors.confirmPassword?.message} />
          <div className="d-flex flex-wrap align-items-center gap-2">
            <button className="btn btn-primary" type="submit" disabled={isSubmitting}>
              {isSubmitting ? 'Saving…' : 'Save password'}
            </button>
            <Link to="/dashboard" className="btn btn-link">Cancel</Link>
          </div>
        </form>
      </section>
    </>
  )
}
