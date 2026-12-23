import { Toaster } from 'sonner'
import { useTheme } from '../lib/theme'

/** Pop-up messages in the same light or dark mode as the page. */
export function ThemedToaster() {
  const { theme } = useTheme()
  return <Toaster richColors position="top-right" theme={theme} />
}
