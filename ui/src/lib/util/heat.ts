/**
 * Farbstufen der Aktivitäts-Heatmaps (Statistik, Instanz-Übersicht): von leer über die zweite Verlaufsfarbe bis zur
 * hellen Akzentfarbe. Als CSS-Ausdrücke, damit sie jeder Änderung des Farbverlaufs sofort folgen.
 */
export const HEAT_LEVELS = [
  '#333333',
  'color-mix(in srgb, var(--accent-to) 32%, #2c2c31)',
  'color-mix(in srgb, var(--accent-to) 68%, #2c2c31)',
  'color-mix(in srgb, var(--accent-from) 60%, var(--accent-to))',
  'color-mix(in srgb, var(--accent-from) 85%, #ffffff)'
] as const;
