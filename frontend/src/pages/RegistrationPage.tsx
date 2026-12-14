import { useForm, useWatch } from 'react-hook-form'
import { Link, Navigate, useNavigate } from 'react-router'
import { registrationSchema } from '../auth/formSchemas'
import { register as registerAccount } from '../auth/session'
import { AuthForm, FormField, validateForm } from '../components/AuthForm'
import { PasswordRequirements } from '../components/PasswordRequirements'
import { ErrorState, LoadingState } from '../components/States'
import { useAuth } from '../hooks/useAuth'
import { errorMessage } from '../services/apiClient'
import type { RegistrationFields } from '../types/auth'

export function RegistrationPage() {
  const auth = useAuth()
  const navigate = useNavigate()
  const { control, register, handleSubmit, setError, clearErrors, formState: { errors, isSubmitting } } =
    useForm<RegistrationFields & { confirmPassword: string }>({
      defaultValues: { fullName: '', email: '', password: '', confirmPassword: '' },
    })
  const password = useWatch({ control, name: 'password' })

  if (auth.status === 'authenticated') return <Navigate to="/dashboard" replace />
  if (auth.status === 'checking') return <LoadingState message="Checking your session…" />

  async function submit(fields: RegistrationFields & { confirmPassword: string }) {
    clearErrors()
    const values = validateForm(registrationSchema, fields, setError)
    if (!values) return
    try {
      await registerAccount({ fullName: values.fullName, email: values.email, password: values.password })
      navigate('/login', { replace: true, state: { notice: 'Your account is ready. Sign in to continue.' } })
    } catch (error) {
      setError('root', { message: errorMessage(error) })
    }
  }

  return (
    <AuthForm title="Create an account">
      {errors.root?.message && <ErrorState message={errors.root.message} />}
      <form noValidate onSubmit={handleSubmit(submit)}>
        <FormField id="register-name" label="Full name" autoComplete="name"
          registration={register('fullName')} error={errors.fullName?.message} />
        <FormField id="register-email" label="Email address" type="email" autoComplete="username"
          registration={register('email')} error={errors.email?.message} />
        <FormField id="register-password" label="Password" type="password" autoComplete="new-password"
          registration={register('password')} error={errors.password?.message} guidanceId="register-password-rules" />
        <PasswordRequirements password={password} id="register-password-rules" />
        <FormField id="register-confirm-password" label="Confirm password" type="password" autoComplete="new-password"
          registration={register('confirmPassword')} error={errors.confirmPassword?.message} />
        <button className="btn btn-primary w-100 mt-1" type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Creating account…' : 'Create account'}
        </button>
      </form>
      <p className="mt-4 mb-0">Already have an account? <Link to="/login" className="fw-semibold">Sign in</Link></p>
    </AuthForm>
  )
}
