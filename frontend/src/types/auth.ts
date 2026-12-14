export type Role = 'Employee' | 'Manager' | 'Admin'

export interface CurrentUser {
  id: string
  roles: Role[]
  fullName?: string
}

export interface LoginFields {
  email: string
  password: string
}

export interface RegistrationFields extends LoginFields {
  fullName: string
}

export interface ChangePasswordFields {
  currentPassword: string
  newPassword: string
}

export interface AccessTokenResponse {
  accessToken: string
  expiresInSeconds: number
}
