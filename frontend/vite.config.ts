import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// In development the API runs on :5096 (dotnet run); in Docker nginx proxies /api instead.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': { target: process.env.API_URL ?? 'http://localhost:5096', changeOrigin: true },
    },
  },
})
