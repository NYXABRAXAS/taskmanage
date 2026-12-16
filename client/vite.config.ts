import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    proxy: { '/api': { target: 'http://localhost:4000', changeOrigin: false } },
  },
  // production build goes straight into the ASP.NET Core app, which serves it
  build: { outDir: '../api/wwwroot', emptyOutDir: true, chunkSizeWarningLimit: 1500 },
})
