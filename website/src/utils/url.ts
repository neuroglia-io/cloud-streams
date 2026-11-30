/** Resolves a path of the site against its base path, e.g. `docs/` to `/cloud-streams/docs/` */
export const href = (path = ''): string => {
  const base = import.meta.env.BASE_URL.replace(/\/$/, '');
  return `${base}/${path.replace(/^\//, '')}`;
};

/** Whether the current path is, or is under, the given path of the site */
export const isActive = (current: string, path: string): boolean => {
  const target = href(path).replace(/\/$/, '');
  const pathname = current.replace(/\/$/, '');
  return pathname === target || pathname.startsWith(target + '/');
};

export const formatDate = (date: Date): string =>
  date.toLocaleDateString('en-GB', { year: 'numeric', month: 'long', day: 'numeric', timeZone: 'UTC' });
