import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'

export default defineConfig(({ mode }) => {
  const { CGMS_API_URL } = loadEnv(mode, process.cwd(), 'CGMS_')

  return {
    plugins: [react()],
    server: {
      proxy: { '/api': CGMS_API_URL || 'http://localhost:5038' },
    },
  }
})
