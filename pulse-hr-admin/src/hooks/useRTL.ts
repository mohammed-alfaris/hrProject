import { useUiStore } from '../store/uiStore'

export function useRTL() {
  const { dir, language } = useUiStore()
  return { isRTL: dir === 'rtl', dir, language }
}
