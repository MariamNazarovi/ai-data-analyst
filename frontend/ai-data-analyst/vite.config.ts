import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// In development the API runs separately (dotnet run → http://localhost:5000). Proxying /api keeps
// the browser on one origin, so the frontend code never needs to know where the API lives and CORS
// is not involved. In the container, nginx does the same job.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: process.env.VITE_API_PROXY_TARGET ?? 'http://localhost:5000',
        changeOrigin: true,
      },
    },
  },
  build: {
    outDir: 'dist',
    sourcemap: false,
    chunkSizeWarningLimit: 900,
  },
});
