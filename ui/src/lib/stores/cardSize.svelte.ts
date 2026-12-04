import { app } from './app.svelte';

/**
 * Größe aller Karten und Listenzeilen (0 = klein, 1 = groß), eingestellt einmal in den Einstellungen.
 * Während der Regler dort gezogen wird, gilt die Vorschau sofort überall; gespeichert wird beim Loslassen.
 */
class CardSize {
  preview = $state<number | null>(null);

  get value(): number {
    const saved = app.settings?.appearance.cardSize;
    return this.preview ?? (typeof saved === 'number' && Number.isFinite(saved) ? Math.min(1, Math.max(0, saved)) : 0.5);
  }

  async save(value: number) {
    this.preview = value;
    await app.saveSettings((s) => (s.appearance.cardSize = value));
    this.preview = null;
  }
}

export const cardSize = new CardSize();
