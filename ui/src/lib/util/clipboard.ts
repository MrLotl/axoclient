import { call } from '../bridge/bridge';

export async function copyText(text: string): Promise<void> {
  try {
    await navigator.clipboard.writeText(text);
  } catch {
    await call('clipboard.write', { text });
  }
}
