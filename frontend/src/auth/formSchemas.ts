import { z } from 'zod'

const email = z.string().trim().max(254, 'Enter an email address of at most 254 characters.')
  .pipe(z.email({ error: 'Enter a valid email address.' }))
export const maximumPasswordLength = 128
export const maximumPasswordLengthMessage = `Use at most ${maximumPasswordLength} characters.`
const password = z.string().min(1, 'Enter your password.').max(maximumPasswordLength, maximumPasswordLengthMessage)
export const passwordRequirements = [
  { message: 'Use more than 8 characters.', isMet: (value: string) => value.length > 8 },
  { message: 'Include an uppercase letter.', isMet: (value: string) => /[A-Z]/.test(value) },
  { message: 'Include a lowercase letter.', isMet: (value: string) => /[a-z]/.test(value) },
  { message: 'Include a number.', isMet: (value: string) => /[0-9]/.test(value) },
  { message: 'Include a special character.', isMet: (value: string) => /[^a-zA-Z0-9]/.test(value) },
]

const newPassword = z.string().max(maximumPasswordLength, maximumPasswordLengthMessage).superRefine((value, context) => {
  for (const requirement of passwordRequirements) {
    if (!requirement.isMet(value)) context.addIssue({ code: 'custom', message: requirement.message })
  }
})

export const loginSchema = z.object({ email, password })
export const userProfileSchema = z.object({
  fullName: z.string().trim().min(1, 'Enter your full name.').max(100, 'Use at most 100 characters.'),
  email,
})
export const registrationSchema = userProfileSchema.extend({
  password: newPassword,
  confirmPassword: z.string(),
}).refine(fields => fields.password === fields.confirmPassword, {
  path: ['confirmPassword'],
  message: 'Passwords must match.',
})
export const changePasswordSchema = z.object({
  currentPassword: password,
  newPassword,
  confirmPassword: z.string(),
}).refine(fields => fields.newPassword === fields.confirmPassword, {
  path: ['confirmPassword'],
  message: 'Passwords must match.',
})
