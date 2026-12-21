import { defineConfig } from 'vite';
import path from 'node:path';

export default defineConfig({
  base: './',
  build: {
    outDir: path.resolve(__dirname, '../WinStickies.App/Assets/editor'),
    emptyOutDir: true,
    sourcemap: false,
    target: 'es2022',
  },
});
