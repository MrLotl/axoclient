import { mount } from 'svelte';
import '@fontsource/barlow/400.css';
import '@fontsource/barlow/500.css';
import '@fontsource/barlow/600.css';
import '@fontsource/barlow/700.css';
import '@fontsource/barlow-condensed/600.css';
import '@fontsource/barlow-condensed/700.css';
import '@fontsource/ibm-plex-mono/400.css';
import '@fontsource/ibm-plex-mono/500.css';
import './app.css';
import App from './App.svelte';

window.addEventListener(
  'wheel',
  (e) => {
    if (e.ctrlKey) {
      e.preventDefault();
    }
  },
  { passive: false, capture: true }
);
window.addEventListener(
  'keydown',
  (e) => {
    if ((e.ctrlKey || e.metaKey) && ['+', '-', '=', '0', 'Add', 'Subtract'].includes(e.key)) {
      e.preventDefault();
    }
  },
  { capture: true }
);

if (import.meta.env.DEV && typeof (window as unknown as { external?: { sendMessage?: unknown } }).external?.sendMessage !== 'function') {
  const { installMockBridge } = await import('./lib/bridge/mock');
  await installMockBridge();
}

const fonts = ['500 14px Barlow', '600 14px Barlow', '700 14px Barlow', '600 15px "Barlow Condensed"', '700 40px "Barlow Condensed"', '400 12px "IBM Plex Mono"'];
await Promise.race([Promise.all(fonts.map((f) => document.fonts.load(f))).catch(() => {}), new Promise((r) => setTimeout(r, 1500))]);

const app = mount(App, { target: document.getElementById('app')! });

export default app;
