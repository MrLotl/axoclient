import { onMount } from 'svelte';
import { app } from './app.svelte';

/** Ein Treffer, den eine Seite selbst in die Suche oben rechts liefert (z. B. eine installierte Mod). */
export interface PageSearchItem {
  label: string;
  sub?: string;
  img?: string | null;
  /** Name für das Instanzbild (eigenes Symbol, sonst Anfangsbuchstaben) */
  box?: string;
  icon?: string;
  /** Text rechts in der Zeile (i18n-Schlüssel), z. B. "palette.acts.show" */
  act?: string;
  run: () => void;
}

/** Weitere Treffer, die erst geladen werden müssen (z. B. Mods bei Modrinth, die noch fehlen). */
export interface PageSearchRemote {
  /** Gruppenüberschrift, schon übersetzt */
  label: () => string;
  /** Ab wie vielen Zeichen gesucht wird */
  minLength?: number;
  load: (query: string) => Promise<PageSearchItem[]>;
}

export interface PageSearchOptions {
  /** Worin gesucht wird, schon übersetzt (z. B. "Mods"); steht in der Suche oben rechts */
  label: () => string;
  /** Treffer der Seite selbst; ohne: die Suche filtert nur die Ansicht */
  items?: (query: string) => PageSearchItem[];
  remote?: PageSearchRemote;
}

/**
 * Suche einer Ansicht über die Suche oben rechts (Strg + K) statt eines eigenen Suchfelds:
 * Solange die Ansicht offen ist, filtert die Eingabe dort zuerst diese Ansicht; die übrige Suche bleibt darunter.
 */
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

/** In einer Komponente aufrufen: meldet die Suche der Ansicht an, solange sie angezeigt wird. */
export function usePageSearch(options: PageSearchOptions): PageSearch {
  const search = new PageSearch(options);
  onMount(() => {
    app.pageSearch = search;
    return () => {
      if (app.pageSearch === search) app.pageSearch = null;
    };
  });
  return search;
}
