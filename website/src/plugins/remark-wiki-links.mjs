// Rewrites the links of wiki pages, e.g. `Security#roles` or `https://github.com/neuroglia-io/cloud-streams/wiki/Security`,
// to the docs pages of the site, e.g. `/docs/security#roles`, so that the wiki's text reads the same on both, and
// serves the links to the root of the site, e.g. in blog posts, under its base path.
import { WIKI_PAGES } from '../wiki.mjs';

const WIKI_URL = 'https://github.com/neuroglia-io/cloud-streams/wiki/';

/** @param {{ base?: string }} options */
export default function remarkWikiLinks({ base = '' } = {}) {
  const root = base.replace(/\/$/, '');
  /** @param {string} url */
  const rewrite = (url) => {
    // Links to the root of the site, e.g. in blog posts, are served under its base path
    if (url.startsWith('/') && !url.startsWith('//')) return root && !url.startsWith(root + '/') ? root + url : url;
    const relative = url.startsWith(WIKI_URL) ? url.slice(WIKI_URL.length) : url;
    if (/^[a-z]+:|^#/i.test(relative)) return url;
    const [page, hash] = relative.split('#');
    if (page === 'Home' || page === '') return `${root}/docs/${hash ? '#' + hash : ''}`;
    const known = WIKI_PAGES.find((p) => p.page === page);
    if (!known) return url;
    return `${root}/docs/${known.slug}/${hash ? '#' + hash : ''}`;
  };
  /** @param {any} node */
  const walk = (node) => {
    if ((node.type === 'link' || node.type === 'definition') && typeof node.url === 'string') node.url = rewrite(node.url);
    if (Array.isArray(node.children)) node.children.forEach(walk);
  };
  return walk;
}
