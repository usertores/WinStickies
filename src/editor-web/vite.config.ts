import { defineConfig, type Plugin } from 'vite';
import path from 'node:path';

// WebView2 always reads woff2, so KaTeX's woff and ttf copies of every font stay out of the app.
const woff2Only: Plugin = {
  name: 'woff2-only',
  enforce: 'pre',
  transform: (code, id) =>
    id.includes('katex') && id.endsWith('.css')
      ? code.replace(/,url\([^)]+\.(?:woff|ttf)\) format\("[^"]+"\)/g, '')
      : undefined,
};

export default defineConfig({
  base: './',
  plugins: [woff2Only],
  build: {
    outDir: path.resolve(__dirname, '../WinStickies.App/Assets/editor'),
    emptyOutDir: true,
    sourcemap: false,
    target: 'es2022',
  },
});
