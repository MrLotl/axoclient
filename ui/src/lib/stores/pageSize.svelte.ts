export const PAGE_SIZES = [24, 48, 96] as const;
const KEY = 'axo.pageSize';

function read(): number {
  try {
    const v = Number(localStorage.getItem(KEY));
    return (PAGE_SIZES as readonly number[]).includes(v) ? v : PAGE_SIZES[0];
  } catch {
    return PAGE_SIZES[0];
  }
}

class PageSize {
  value = $state(read());

  set(v: number) {
    this.value = v;
    try {
      localStorage.setItem(KEY, String(v));
    } catch {
    }
  }

  for(source: string): number {
    return Math.min(this.value, source === 'curseforge' ? 50 : 100);
  }
}

export const pageSize = new PageSize();
