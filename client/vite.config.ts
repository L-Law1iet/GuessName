import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      // ws: true 讓 SignalR 的 WebSocket 連線也經由 proxy 轉發。
      '/gamehub': { target: 'http://localhost:5080', ws: true },
    },
  },
})
