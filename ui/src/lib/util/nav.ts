import type { Page } from '../stores/app.svelte';

export interface NavItem {
  page: Page;
  label: string;
  icon: string;
  also?: Page[];
}

// Ebene 1 der Navigation. Topbar und Sidebar zeigen dieselben Bereiche in derselben Reihenfolge.
export const navItems: NavItem[] = [
  { page: 'home', label: 'app.nav.home', icon: 'play' },
  { page: 'instances', label: 'app.nav.instances', icon: 'instances', also: ['instance', 'instanceCreate', 'modpacks'] },
  { page: 'localServers', label: 'app.nav.localServers', icon: 'servers', also: ['localServer'] },
  { page: 'skins', label: 'app.nav.skins', icon: 'skins' },
  { page: 'screenshots', label: 'app.nav.screenshots', icon: 'camera' },
  { page: 'stats', label: 'app.nav.stats', icon: 'stats' },
  { page: 'console', label: 'app.nav.console', icon: 'console' },
  { page: 'settings', label: 'app.nav.settings', icon: 'settings' }
];

export function isCurrentNav(item: NavItem, page: Page): boolean {
  return page === item.page || (item.also?.includes(page) ?? false);
}
