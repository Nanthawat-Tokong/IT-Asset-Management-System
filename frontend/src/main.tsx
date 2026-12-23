import './zodConfig'
import '@fontsource/sarabun/400.css'
import '@fontsource/sarabun/600.css'
import './index.css'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App.tsx'
import { AuthProvider } from './auth/AuthProvider'
import { ThemedToaster } from './components/ThemedToaster'
import { startTheme } from './lib/theme'

startTheme()

const queryClient = new QueryClient({
  defaultOptions: { queries: { retry: false, refetchOnWindowFocus: false } },
})

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <App />
      </AuthProvider>
      <ThemedToaster />
    </QueryClientProvider>
  </StrictMode>,
)
