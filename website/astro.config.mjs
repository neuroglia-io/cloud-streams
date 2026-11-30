// @ts-check
import { defineConfig } from 'astro/config';
import mdx from '@astrojs/mdx';
import react from '@astrojs/react';
import sitemap from '@astrojs/sitemap';
import tailwindcss from '@tailwindcss/vite';
import remarkWikiLinks from './src/plugins/remark-wiki-links.mjs';

// The deployment workflow passes the origin and base path that GitHub Pages serves the site at: the project URL
// (https://neuroglia-io.github.io/cloud-streams) until a custom domain is configured, then that domain, at its root
const site = process.env.SITE_ORIGIN || 'https://neuroglia-io.github.io';
const base = process.env.SITE_BASE_PATH ?? '/cloud-streams';

// https://astro.build/config
export default defineConfig({
  site,
  base: base || '/',
  trailingSlash: 'ignore',
  integrations: [mdx(), react(), sitemap()],
  markdown: {
    remarkPlugins: [[remarkWikiLinks, { base }]],
    syntaxHighlight: { type: 'shiki', excludeLangs: ['mermaid'] },
    shikiConfig: {
      themes: { light: 'github-light', dark: 'github-dark-dimmed' },
      wrap: false,
    },
  },
  vite: {
    plugins: [tailwindcss()],
    // mermaid, loaded only by the docs pages that draw a diagram, is a large chunk on its own
    build: { chunkSizeWarningLimit: 3000 },
  },
});
