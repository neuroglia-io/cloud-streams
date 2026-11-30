import { defineCollection } from 'astro:content';
import { glob } from 'astro/loaders';
import { z } from 'astro/zod';
import { WIKI_PAGES } from './wiki.mjs';

// The documentation is the wiki, synchronized into .wiki by `npm run wiki`
const docs = defineCollection({
  loader: glob({
    base: './.wiki',
    pattern: WIKI_PAGES.map((p) => `${p.page}.md`),
    generateId: ({ entry }) => WIKI_PAGES.find((p) => `${p.page}.md` === entry)?.slug ?? entry.replace(/\.md$/, '').toLowerCase(),
  }),
});

const blog = defineCollection({
  loader: glob({ base: './src/content/blog', pattern: '**/[^_]*.{md,mdx}' }),
  schema: z.object({
    title: z.string(),
    description: z.string(),
    author: z.string(),
    date: z.coerce.date(),
    tags: z.array(z.string()).default([]),
    teaser: z.string().optional(),
  }),
});

export const collections = { docs, blog };
