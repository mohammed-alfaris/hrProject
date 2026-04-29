import { create } from 'zustand'
import { persist } from 'zustand/middleware'
import i18n from '../i18n'

type Language = 'en' | 'ar'
type Dir = 'ltr' | 'rtl'

interface UiState {
  language: Language
  dir: Dir
  sidebarOpen: boolean
  setLanguage: (lang: Language) => void
  toggleSidebar: () => void
  setSidebarOpen: (open: boolean) => void
}

export const useUiStore = create<UiState>()(
  persist(
    (set) => ({
      language: 'ar',
      dir: 'rtl',
      sidebarOpen: true,
      setLanguage: (lang) => {
        const dir: Dir = lang === 'ar' ? 'rtl' : 'ltr'
        document.documentElement.dir = dir
        document.documentElement.lang = lang
        i18n.changeLanguage(lang)
        set({ language: lang, dir })
      },
      toggleSidebar: () => set((s) => ({ sidebarOpen: !s.sidebarOpen })),
      setSidebarOpen: (open) => set({ sidebarOpen: open }),
    }),
    { name: 'pulse-hr-ui', partialize: (s) => ({ language: s.language, dir: s.dir, sidebarOpen: s.sidebarOpen }) },
  ),
)
