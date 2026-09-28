import { request } from './client'
import type {
  AuthResponse,
  ChangePasswordRequest,
  CurrentUser,
  ForgotPasswordRequest,
  LoginRequest,
  MessageResponse,
  RegisterRequest,
  RegisterResponse,
  ResetPasswordRequest,
} from './types'

/** One function per endpoint on `AuthController`. */
export const authApi = {
  register: (body: RegisterRequest) =>
    request<RegisterResponse>('/auth/register', { method: 'POST', body, anonymous: true }),

  login: (body: LoginRequest) =>
    request<AuthResponse>('/auth/login', { method: 'POST', body, anonymous: true }),

  /** The cookie identifies the session; a token is sent only if the API returned one in the body. */
  logout: (refreshToken?: string) =>
    request<void>('/auth/logout', { method: 'POST', body: { refreshToken }, anonymous: true }),

  logoutEverywhere: () => request<void>('/auth/logout-everywhere', { method: 'POST' }),

  forgotPassword: (body: ForgotPasswordRequest) =>
    request<MessageResponse>('/auth/forgot-password', { method: 'POST', body, anonymous: true }),

  resetPassword: (body: ResetPasswordRequest) =>
    request<MessageResponse>('/auth/reset-password', { method: 'POST', body, anonymous: true }),

  changePassword: (body: ChangePasswordRequest) =>
    request<MessageResponse>('/auth/change-password', { method: 'POST', body }),

  me: (signal?: AbortSignal) => request<CurrentUser>('/auth/me', signal ? { signal } : {}),
}
