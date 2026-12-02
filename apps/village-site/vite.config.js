// apps/village-site/vite.config.js
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import { fileURLToPath } from 'node:url'

const page = (file) => fileURLToPath(new URL(file, import.meta.url))

export default defineConfig({
  plugins: [react()],
  build: {
    outDir: 'dist',
    sourcemap: false,
    rollupOptions: {
      input: {
        main: page('./index.html'),
        // Standalone holiday game (Street View). Its Google Maps key comes from VITE_GOOGLE_MAPS_KEY at build time.
        findSanta: page('./find-santa.html'),
      },
    },
  },
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: process.env.VITE_API_BASE_URL || 'https://func-village-prod.azurewebsites.net',
        changeOrigin: true,
      },
    },
  },
})
