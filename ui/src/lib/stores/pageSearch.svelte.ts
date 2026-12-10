import { onMount } from 'svelte';
import { app } from './app.svelte';

export interface PageSearchItem {
  label: string;
  sub?: string;
  img?: string | null;
  box?: string;
  icon?: string;
  act?: string;
  run: () => void;
}

export interface PageSearchRemote {
  label: () => string;
  minLength?: number;
  load: (query: string) => Promise<PageSearchItem[]>;
}

export interface PageSearchOptions {
  label: () => string;
  items?: (query: string) => PageSearchItem[];
  remote?: PageSearchRemote;
}

export class PageSearch {
  query = $state('');
  readonly options: PageSearchOptions;

  constructor(options: PageSearchOptions) {
    this.options = options;
  }

  get label(): string {
    return this.options.label();
  }

  get active(): boolean {
    return this.query.trim().length > 0;
  }

  clear() {
    this.query = '';
  }
}

export function usePageSearch(options: PageSearchOptions): PageSearch {
  const search = new PageSearch(options);
  onMount(() => {
    app.pageSearch = search;
    return () => {
      if (app.pageSearch === search) {
        app.pageSearch = null;
      }
    };
  });
  return search;
}
