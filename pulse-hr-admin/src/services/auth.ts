import { api } from '../lib/api'

export interface LoginResponse {
  accessToken: string
  refreshToken: string
  user: { id: string; username: string; email: string; role: string; employeeId: string | null }
}

export const authService = {
  login: (username: string, password: string) =>
    api.post<LoginResponse>('/auth/login', { username, password }).then(r => r.data),

  refresh: (refreshToken: string) =>
    api.post<{ accessToken: string; refreshToken: string }>('/auth/refresh', { refreshToken }).then(r => r.data),

  logout: (refreshToken: string) =>
    api.post('/auth/logout', { refreshToken }),
}
