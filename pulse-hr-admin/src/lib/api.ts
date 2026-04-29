import axios from 'axios'
import i18n from '../i18n'
import { useAuthStore } from '../store/authStore'

// Default to a same-origin relative path so prod (nginx reverse-proxies /api/* → api container)
// works out of the box. In dev, set VITE_API_URL=http://localhost:5097/api/v1 in .env.local.
const BASE_URL = import.meta.env.VITE_API_URL ?? '/api/v1'

export const api = axios.create({
  baseURL: BASE_URL,
  headers: { 'Content-Type': 'application/json' },
})

api.interceptors.request.use((config) => {
  const token = useAuthStore.getState().accessToken
  if (token) config.headers.Authorization = `Bearer ${token}`
  // Send the active UI language so the API can localize fields like department.name.
  const lang = i18n.language?.startsWith('ar') ? 'ar' : 'en'
  config.headers['Accept-Language'] = lang
  return config
})

let refreshing = false
let queue: Array<(token: string) => void> = []

api.interceptors.response.use(
  (res) => res,
  async (error) => {
    const original = error.config
    // Skip the refresh dance on the auth endpoints themselves — a 401 from /auth/login
    // is the user's own bad password, not an expired session, and triggering a refresh
    // here ends up calling logout() and redirecting, which destroys the inline error UI.
    const url = (original?.url || '') as string
    const isAuthEndpoint = url.endsWith('/auth/login') || url.endsWith('/auth/refresh')
    if (error.response?.status === 401 && !original._retry && !isAuthEndpoint) {
      original._retry = true
      if (refreshing) {
        return new Promise((resolve) => {
          queue.push((token) => {
            original.headers.Authorization = `Bearer ${token}`
            resolve(api(original))
          })
        })
      }
      refreshing = true
      try {
        const { refreshToken } = useAuthStore.getState()
        const { data } = await axios.post(`${BASE_URL}/auth/refresh`, { refreshToken })
        useAuthStore.getState().setAccessToken(data.accessToken)
        if (data.refreshToken) useAuthStore.getState().setRefreshToken(data.refreshToken)
        queue.forEach((cb) => cb(data.accessToken))
        queue = []
        original.headers.Authorization = `Bearer ${data.accessToken}`
        return api(original)
      } catch {
        useAuthStore.getState().logout()
        window.location.href = '/login'
        return Promise.reject(error)
      } finally {
        refreshing = false
      }
    }
    return Promise.reject(error)
  },
)
