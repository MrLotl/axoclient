import type { TextRef } from '../types';

interface PhotinoExternal {
  sendMessage(message: string): void;
  receiveMessage(callback: (message: string) => void): void;
}

function host(): PhotinoExternal {
  return (window as unknown as { external: PhotinoExternal }).external;
}

export class BridgeError extends Error {
  constructor(public readonly text: TextRef) {
    super(text.code);
  }
}

type Handler = (data: any) => void;

const pending = new Map<number, { resolve: (v: any) => void; reject: (e: unknown) => void }>();
const listeners = new Map<string, Set<Handler>>();
let nextId = 1;
let connected = false;

const tokenKey = 'axo.bridge';
// Erst beim Aufruf prüfen: die Test-Brücke im Dev-Server wird nach diesem Modul installiert.
const photino = () => typeof window !== 'undefined' && !!host() && typeof host().sendMessage === 'function';
const browserToken = photino() ? null : readBrowserToken();
let socket: WebSocket | null = null;
const outbox: string[] = [];

function readBrowserToken(): string | null {
  if (typeof window === 'undefined' || typeof location === 'undefined') {
    return null;
  }
  const params = new URLSearchParams(location.search);
  const fromUrl = params.get('bridge');
  if (fromUrl) {
    sessionStorage.setItem(tokenKey, fromUrl);
    params.delete('bridge');
    const rest = params.toString();
    history.replaceState(history.state, '', location.pathname + (rest ? '?' + rest : '') + location.hash);
    return fromUrl;
  }
  return sessionStorage.getItem(tokenKey);
}

function hasHost(): boolean {
  return photino() || browserToken !== null;
}

function openSocket() {
  const ws = new WebSocket(`${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/bridge?token=${encodeURIComponent(browserToken!)}`);
  socket = ws;
  ws.onopen = () => {
    for (const message of outbox.splice(0)) {
      ws.send(message);
    }
  };
  ws.onmessage = (e) => receive(String(e.data));
  ws.onclose = () => {
    socket = null;
    for (const entry of pending.values()) {
      entry.reject(new BridgeError({ code: 'errors.offline' }));
    }
    pending.clear();
    setTimeout(openSocket, 2000);
  };
}

function send(message: string) {
  if (photino()) {
    host().sendMessage(message);
  } else if (socket?.readyState === WebSocket.OPEN) {
    socket.send(message);
  } else {
    outbox.push(message);
  }
}

function connect() {
  if (connected || !hasHost()) {
    return;
  }
  connected = true;
  if (photino()) {
    host().receiveMessage(receive);
  } else {
    openSocket();
  }
}

function receive(raw: string) {
  let message: any;
  try {
    message = JSON.parse(raw);
  } catch {
    return;
  }
  if (message.kind === 'reply') {
    const entry = pending.get(message.id);
    if (!entry) {
      return;
    }
    pending.delete(message.id);
    if (message.ok) {
      entry.resolve(message.data);
    } else {
      entry.reject(new BridgeError(message.error ?? { code: 'errors.unexpected' }));
    }
  } else if (message.kind === 'event') {
    listeners.get(message.type)?.forEach((h) => {
      try {
        h(message.data);
      } catch (e) {
        console.error(`Fehler im Handler für ${message.type}`, e);
      }
    });
    listeners.get('*')?.forEach((h) => h({ type: message.type, data: message.data }));
  }
}

export function call<T = unknown>(type: string, data?: unknown): Promise<T> {
  connect();
  if (!hasHost()) {
    return Promise.reject(new BridgeError({ code: 'errors.offline' }));
  }
  const id = nextId++;
  return new Promise<T>((resolve, reject) => {
    pending.set(id, { resolve, reject });
    send(JSON.stringify({ id, type, data: data ?? null }));
  });
}

export function on<T = any>(type: string, handler: (data: T) => void): () => void {
  connect();
  let set = listeners.get(type);
  if (!set) {
    listeners.set(type, (set = new Set()));
  }
  set.add(handler as Handler);
  return () => set!.delete(handler as Handler);
}

export function isHosted(): boolean {
  return hasHost();
}

export function inBrowser(): boolean {
  return !photino() && browserToken !== null;
}
