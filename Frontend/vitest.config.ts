import { defineConfig, mergeConfig } from 'vitest/config'
import viteConfig from './vite.config'

export default mergeConfig(
  viteConfig({ mode: 'test', command: 'serve' }),
  defineConfig({
    test: {
      environment: 'jsdom',
      globals: true,
      setupFiles: ['./src/test/setup.ts'],
      // The Playwright end-to-end specs (e2e/) run with `npm run e2e`, against a running stack
      include: ['src/**/*.test.{ts,tsx}'],
      css: false,
    },
  }),
)
