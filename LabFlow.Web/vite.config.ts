import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// The API runs with the http profile of LabFlow.Api (dotnet run --launch-profile http). Requests to /api and /health
// are forwarded to it, so the browser sees one origin and the API needs no CORS.
const api = 'http://localhost:5025'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api': api,
      '/health': api,
    },
  },
  test: {
    environment: 'jsdom',
    // palette.test.ts reads theme.css as text (?raw); vitest leaves other CSS unprocessed.
    css: { include: [/theme\.css/] },
  },
})
