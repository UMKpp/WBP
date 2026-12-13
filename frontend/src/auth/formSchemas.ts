import { z } from 'zod'

const email = z.string().trim().max(254, 'Enter an email address of at most 254 characters.')
  .pipe(z.email({ error: 'Enter a valid email address.' }))
const password = z.string().min(1, 'Enter your password.').max(128, 'Use at most 128 characters.')
const newPassword = z.string().min(8, 'Use at least 8 characters.').max(128, 'Use at most 128 characters.')
  .regex(/[A-Z]/, 'Include an uppercase letter.')
  .regex(/[a-z]/, 'Include a lowercase letter.')
  .regex(/[0-9]/, 'Include a number.')
  .regex(/[^a-zA-Z0-9]/, 'Include a symbol.')

export const loginSchema = z.object({ email, password })
export const registrationSchema = z.object({
  fullName: z.string().trim().min(1, 'Enter your full name.').max(100, 'Use at most 100 characters.'),
  email,
  password: newPassword,
})
export const changePasswordSchema = z.object({
  currentPassword: password,
  newPassword,
  confirmPassword: z.string(),
}).refine(fields => fields.newPassword === fields.confirmPassword, {
  path: ['confirmPassword'],
  message: 'Passwords must match.',
})
