import { useForm } from 'react-hook-form'
import { Link, Navigate, useLocation, useNavigate } from 'react-router'
import { loginSchema } from '../auth/formSchemas'
import { signIn } from '../auth/session'
import { AuthForm, FormField, validateForm } from '../components/AuthForm'
import { ErrorState, LoadingState } from '../components/States'
import { useAuth } from '../hooks/useAuth'
import { errorMessage } from '../services/apiClient'
import type { LoginFields } from '../types/auth'

export function LoginPage() {
  const auth = useAuth()
  const navigate = useNavigate()
  const location = useLocation()
  const notice: unknown = location.state?.notice
  const { register, handleSubmit, setError, clearErrors, formState: { errors, isSubmitting } } =
    useForm<LoginFields>({ defaultValues: { email: '', password: '' } })

  if (auth.status === 'authenticated') return <Navigate to="/dashboard" replace />
  if (auth.status === 'checking') return <LoadingState message="Checking your session…" />

  async function submit(fields: LoginFields) {
    clearErrors()
    const values = validateForm(loginSchema, fields, setError)
    if (!values) return
    try {
      await signIn(values)
      navigate('/dashboard', { replace: true })
    } catch (error) {
      setError('root', { message: errorMessage(error) })
    }
  }

  return (
    <AuthForm title="Sign in" description="Use your email and password to access your workspace.">
      {typeof notice === 'string' && <p className="alert alert-success" role="status">{notice}</p>}
      {errors.root?.message && <ErrorState message={errors.root.message} />}
      <form noValidate onSubmit={handleSubmit(submit)}>
        <FormField id="login-email" label="Email address" type="email" autoComplete="username"
          registration={register('email')} error={errors.email?.message} />
        <FormField id="login-password" label="Password" type="password" autoComplete="current-password"
          registration={register('password')} error={errors.password?.message} />
        <button className="btn btn-primary w-100 mt-1" type="submit" disabled={isSubmitting}>
          {isSubmitting ? 'Signing in…' : 'Sign in'}
        </button>
      </form>
      <p className="mt-4 mb-0">New to Workspace Booking? <Link to="/register">Create an account</Link></p>
    </AuthForm>
  )
}
