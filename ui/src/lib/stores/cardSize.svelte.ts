import { app } from './app.svelte';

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
