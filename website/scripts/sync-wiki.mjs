// Clones the wiki, which holds the documentation, into .wiki, or pulls it when it's there already. The docs pages are
// generated from it at build time, so that the wiki stays their only source.
import { execFileSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const dir = fileURLToPath(new URL('../.wiki', import.meta.url));
const repository = process.env.WIKI_REPOSITORY || 'https://github.com/neuroglia-io/cloud-streams.wiki.git';
const git = (...args) => execFileSync('git', args, { stdio: 'inherit' });

if (existsSync(dir)) git('-C', dir, 'pull', '--ff-only', '--quiet');
else git('clone', '--depth', '1', '--quiet', repository, dir);
console.log(`The wiki is in ${dir}`);
