# Cloud Streams website

The website of Cloud Streams, served by GitHub Pages at https://neuroglia-io.github.io/cloud-streams. It's built with [Astro](https://astro.build), [Tailwind CSS](https://tailwindcss.com) and [daisyUI](https://daisyui.com), with [React](https://react.dev) for the filter playground and [Shiki](https://shiki.style) for code.

- **Docs** are generated from the [wiki](https://github.com/neuroglia-io/cloud-streams/wiki), which stays their only source: edit the wiki, and the site is redeployed. `src/wiki.mjs` lists the pages and their order, and `src/plugins/remark-wiki-links.mjs` turns links between wiki pages into links between docs pages.
- **Blog** posts are Markdown files in `src/content/blog`, one per release in `releases/`.
- **Deployment:** `.github/workflows/website.yml` builds the site on pull requests, and deploys it on changes to `main` and to the wiki.

## Develop

Node.js 24 is required (see `.nvmrc`).

```shell
npm install
npm run wiki     # clones the wiki into .wiki, or pulls it
npm run dev      # serves the site at http://localhost:4321/cloud-streams/
npm run build    # builds it into dist
```

The site is served under `/cloud-streams` by default. `SITE_ORIGIN` and `SITE_BASE_PATH` override the origin and the base path, e.g. `SITE_ORIGIN=https://cloud-streams.io SITE_BASE_PATH=` for a custom domain.
