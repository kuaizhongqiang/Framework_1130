import { defineConfig } from 'vitest/config';

// Pure-function unit tests only: no jsdom, no browser globals.
export default defineConfig({
  test: {
    environment: 'node',
    include: ['src/**/*.test.ts'],
  },
});
