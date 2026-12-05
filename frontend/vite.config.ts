import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';
import { VitePWA } from 'vite-plugin-pwa';
import path from 'path';

export default defineConfig({
  plugins: [
    react(),
    tailwindcss(),
    VitePWA({
      registerType: 'autoUpdate',
      includeAssets: [
        'branding/favicon.ico',
        'branding/favicon-32.png',
        'branding/favicon-64.png',
        'branding/apple-touch-icon.png',
        'branding/logo-128.png',
        'branding/logo-192.png',
        'branding/logo-256.png',
        'branding/logo-512.png',
      ],
      manifest: {
        name: 'WDTECH Força de Vendas',
        short_name: 'WDTECH Vendas',
        description: 'A tecnologia em suas mãos. Força de vendas integrada ao ERP Nereus.',
        theme_color: '#030817',
        background_color: '#030817',
        display: 'standalone',
        orientation: 'any',
        start_url: '/',
        icons: [
          {
            src: '/branding/logo-192.png',
            sizes: '192x192',
            type: 'image/png',
            purpose: 'any',
          },
          {
            src: '/branding/logo-512.png',
            sizes: '512x512',
            type: 'image/png',
            purpose: 'any maskable',
          },
        ],
      },
      workbox: {
        globPatterns: ['**/*.{js,css,html,ico,png,woff2}'],
        maximumFileSizeToCacheInBytes: 3 * 1024 * 1024,
        runtimeCaching: [
          {
            urlPattern: /^\/api\/(produtos|clientes|pagamentos|dashboard)/i,
            handler: 'NetworkFirst',
            options: {
              cacheName: 'wdtech-api-cache',
              expiration: {
                maxEntries: 200,
                maxAgeSeconds: 60 * 60 * 24,
              },
            },
          },
        ],
      },
    }),
  ],
  resolve: {
    alias: {
      '@': path.resolve(__dirname, './src'),
    },
  },
  server: {
    port: 5173,
    proxy: {
      '/api': {
        target: 'http://localhost:5080',
        changeOrigin: true,
      },
    },
  },
});
