import type { InitData, InstanceSummary, LauncherSettings, TextRef, UiState } from '../../types';
import {
  account,
  createContent,
  createDays,
  createForeignLaunchers,
  createInstances,
  createPlaytime,
  createProjects,
  createScreenshots,
  createServers,
  createSettings,
  createUiState,
  createWorlds,
  minecraftVersions,
  presets,
  toInstance,
  type Scenario
} from './data';
import { createServerMocks, friends } from './servers';

type Handler = (data: any) => unknown;
type Listener = (message: string) => void;

export class MockBridge {
  private readonly listeners: Listener[] = [];
  private readonly handlers: Record<string, Handler>;
  private settings: LauncherSettings;
  private ui: UiState;
  private instances: InstanceSummary[];
  private accounts = [account];

  constructor(
    private readonly scenario: Scenario,
    private readonly latency: number
  ) {
    this.instances = scenario === 'full' ? createInstances() : [];
    this.settings = createSettings(scenario !== 'first');
    this.ui = createUiState(this.instances);
    if (scenario === 'first') {
      this.accounts = [];
    }
    this.handlers = this.createHandlers();
  }

  async install(): Promise<void> {
    (window as unknown as { external: unknown }).external = {
      sendMessage: (raw: string) => void this.receive(raw),
      receiveMessage: (listener: Listener) => this.listeners.push(listener)
    };
    console.info(`[Test-Brücke] aktiv, Szenario "${this.scenario}". Wechseln mit ?mock=full | first | empty, Ladezeit mit &latency=ms`);
  }

  private async receive(raw: string): Promise<void> {
    const { id, type, data } = JSON.parse(raw) as { id: number; type: string; data: unknown };
    await new Promise((resolve) => setTimeout(resolve, this.delayFor(type)));
    const handler = this.handlers[type];
    if (!handler) {
      console.warn(`[Test-Brücke] keine Antwort für "${type}"`, data);
    }
    try {
      const result = handler ? await handler(data) : null;
      this.send({ kind: 'reply', id, ok: true, data: result ?? null });
    } catch (error) {
      this.send({ kind: 'reply', id, ok: false, error: (error as TextRef)?.code ? error : { code: 'errors.unexpected', params: { message: String(error) } } });
    }
  }

  private delayFor(type: string): number {
    if (type.startsWith('window.') || type === 'state.update' || type === 'settings.save') {
      return 0;
    }
    return this.latency * (0.6 + Math.random() * 0.8);
  }

  private send(message: unknown): void {
    const raw = JSON.stringify(message);
    this.listeners.forEach((listener) => listener(raw));
  }

  private emit(type: string, data: unknown = null): void {
    setTimeout(() => this.send({ kind: 'event', type, data }), 0);
  }

  private find(id: string): InstanceSummary {
    const instance = this.instances.find((i) => i.id === id);
    if (!instance) {
      throw new Error(`Instanz ${id} gibt es nicht`);
    }
    return instance;
  }

  private createHandlers(): Record<string, Handler> {
    const empty = () => [];
    const done = () => null;
    return {
      'app.init': (): InitData => ({
        version: '1.4.0-test',
        shortVersion: '1.4.0',
        settings: this.settings,
        state: this.ui,
        accounts: this.accounts,
        needsLogin: false,
        setupDone: this.settings.setupDone,
        devAuth: true,
        curseForge: true,
        unread: 2,
        update: null,
        jobs: [],
        running: [],
        serviceAvailable: true,
        totalRamMb: 32768,
        axoModVersions: ['1.21.4', '1.21.1', '1.20.1'],
        axoModByLoader: { fabric: ['1.21.4', '1.21.1', '1.20.1'], forge: ['1.20.1'] },
        presets
      }),
      'settings.save': (d: { settings: LauncherSettings }) => (this.settings = d.settings),
      'settings.completeSetup': () => (this.settings = { ...this.settings, setupDone: true }),
      'settings.checkJava': () => ({ ok: true, version: '21.0.5' }),
      'state.update': (patch: Partial<UiState>) => (this.ui = { ...this.ui, ...patch }),
      'appearance.contrast': () => ({ ok: true }),

      'accounts.list': () => this.accounts,
      'accounts.login': () => {
        this.accounts = [account];
        this.emit('accounts.changed', this.accounts);
        return { uuid: account.uuid, name: account.name, accounts: this.accounts };
      },
      'accounts.switch': () => this.accounts,
      'accounts.remove': () => {
        this.accounts = [];
        this.emit('accounts.changed', this.accounts);
        return null;
      },

      'instances.list': () => this.instances,
      'instances.get': (d: { id: string }) => {
        const summary = this.find(d.id);
        return { instance: toInstance(summary), summary, worlds: 9, axoModSupported: summary.loader === 'fabric', effectiveMemoryMb: summary.modCount > 100 ? 8192 : 4096 };
      },
      'instances.create': (d: { name: string; minecraft: string; loader: InstanceSummary['loader']; loaderVersion: string | null }) => {
        const id = `test-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 6)}`;
        const summary: InstanceSummary = {
          ...createInstances()[3],
          id,
          name: d.name,
          minecraftVersion: d.minecraft,
          loader: d.loader,
          loaderVersion: d.loaderVersion,
          artSeed: id,
          createdAt: new Date().toISOString(),
          lastPlayed: null,
          totalSeconds: 0,
          modCount: 0
        };
        this.instances = [summary, ...this.instances];
        this.emit('instances.changed');
        return toInstance(summary);
      },
      'instances.update': (d: { id: string; name?: string }) => {
        const summary = this.find(d.id);
        if (d.name) {
          summary.name = d.name;
        }
        this.emit('instances.changed');
        return toInstance(summary);
      },
      'instances.delete': (d: { id: string }) => {
        this.instances = this.instances.filter((i) => i.id !== d.id);
        this.emit('instances.changed');
        return null;
      },
      'instances.activity': (d: { id: string }) => {
        const summary = this.find(d.id);
        const days = summary.totalSeconds ? createDays(d.id.length, 40) : {};
        return { totalSeconds: summary.totalSeconds, firstPlayed: summary.createdAt, lastPlayed: summary.lastPlayed, lastSessionSeconds: 5400, days };
      },
      'instances.places': (d: { id: string }) =>
        this.find(d.id).totalSeconds
          ? [
              { kind: 'server', id: 'play.example.net', name: 'Minecraft Server', iconUrl: null, seconds: 141 * 3600, lastPlayed: new Date().toISOString(), exists: true },
              { kind: 'world', id: 'New_World', name: 'New World', iconUrl: null, seconds: 2.3 * 3600, lastPlayed: new Date().toISOString(), exists: true }
            ]
          : [],
      'instances.size': () => ({ worlds: 820_000_000, mods: 1_240_000_000, rest: 310_000_000 }),
      'instances.diagnose': empty,
      'instances.launch': (d: { id: string }) => {
        const summary = this.find(d.id);
        summary.running = true;
        this.emit('game.started', { instanceId: d.id, name: summary.name });
        this.emit('instances.changed');
        return null;
      },
      'instances.stop': (d: { id: string }) => {
        this.find(d.id).running = false;
        this.emit('game.exited', { instanceId: d.id, exitCode: 0 });
        this.emit('instances.changed');
        return null;
      },

      'versions.list': () => minecraftVersions.map((id) => ({ id, type: 'release' })),
      'loaders.versions': (d: { loader: string }) =>
        (d.loader === 'fabric' ? ['0.16.10', '0.16.9', '0.16.5'] : ['47.3.0', '47.2.0']).map((version, i) => ({ version, stable: true, recommended: i === 0 })),

      'content.list': (d: { id: string; type: string }) => createContent(d.id, d.type, this.find(d.id).modCount),
      'content.updates': empty,
      'content.search': (d: { kind?: string; page?: number; query?: string }) => ({ items: createProjects(d.kind ?? 'mod', d.page ?? 0, 20, d.query ?? ''), total: 480 }),
      'content.details': (d: { id: string }) => ({
        project: createProjects('mod', 0, 1, '')[0],
        body: '<p>Beschreibung aus der Test-Brücke.</p>',
        bodyIsHtml: true,
        gallery: [],
        links: [],
        license: 'MIT',
        followers: 1200,
        published: new Date().toISOString(),
        clientSide: 'required',
        serverSide: 'optional',
        id: d.id
      }),
      'content.projectVersions': empty,
      'modpacks.versions': empty,
      'datapacks.list': empty,

      'worlds.list': (d: { id: string }) => (this.find(d.id).totalSeconds ? createWorlds(d.id) : []),
      'worlds.backups': empty,
      'serverlist.list': (d: { id: string }) => (this.find(d.id).totalSeconds ? createServers() : []),
      'server.ping': (d: { address: string }) => ({ online: !d.address.startsWith('10.'), players: 34, maxPlayers: 200, motd: 'Ein Testserver', latencyMs: 28, favicon: null, version: '1.20.1' }),
      'screenshots.all': () => createScreenshots(this.instances),
      'stats.playtime': () => createPlaytime(this.instances),
      'storage.scan': () => ({
        instances: this.instances.map((i) => ({ id: i.id, name: i.name, worlds: 200_000_000, mods: i.modCount * 4_000_000, rest: 60_000_000 })),
        backups: 400_000_000,
        game: 900_000_000,
        java: 600_000_000,
        cache: 120_000_000,
        logs: 30_000_000,
        servers: 0,
        total: 4_000_000_000,
        gameLogs: 12_000_000,
        inactive: null
      }),
      'performance.get': () => ({
        advice: {
          recommended: 'balanced',
          current: 'balanced',
          totalMemoryMb: 32768,
          dedicatedGraphics: true,
          graphicsName: 'Test-Grafikkarte',
          sharedVideo: false,
          profiles: (['quiet', 'balanced', 'max'] as const).map((id, i) => ({
            id,
            memoryMb: [3072, 4096, 6144][i],
            renderDistance: [8, 12, 20][i],
            simulationDistance: [6, 10, 12][i],
            maxFps: [60, 144, 260][i],
            graphicsMode: i,
            particles: 2 - i,
            entityShadows: i > 0,
            tunedJava: i > 0
          }))
        },
        sessions: [],
        modSets: {}
      }),
      'diagnostics.run': empty,
      'keys.conflicts': empty,
      'console.sources': empty,
      'console.lines': empty,
      'localServers.list': empty,
      'import.scan': () => createForeignLaunchers(),
      'import.ownSources': () => ({ id: 'axoclient', name: 'AxoClient', installed: false, instances: [], problem: null }),
      'import.run': (d: { choices: { name: string; loader: InstanceSummary['loader']; minecraftVersion: string }[] }) =>
        d.choices.map((choice) => {
          const created = this.handlers['instances.create']({ name: choice.name, minecraft: choice.minecraftVersion, loader: choice.loader, loaderVersion: null }) as { id: string };
          return { name: choice.name, instanceId: created.id, notes: [], error: null };
        }),

      'social.state': () => ({ friends: this.accounts.length ? friends : [], inbox: [], me: this.accounts.length ? { uuid: account.uuid, name: account.name, role: 'admin' } : null, available: true }),
      'social.blocked': empty,
      'notifications.list': () => ({ items: [], unread: 0 }),
      'packs.list': empty,
      'party.state': done,
      'chat.unread': () => ({ friends: {}, party: 0 }),
      'skins.list': empty,
      'skins.profile': () => ({ uuid: account.uuid, name: account.name, skinUrl: null, model: 'classic', capes: [] }),
      'capes.list': empty,
      'capes.official': empty,
      'emotes.list': () => ({ builtin: [], imported: [], slots: [null, null, null, null, null, null, null, null] }),
      'update.state': () => ({ previous: null }),
      'update.check': done,
      'sync.state': () => ({ hasProfile: true }),
      'devices.list': empty,
      'admin.totp.status': () => ({ configured: false, elevatedUntil: null, lockedUntil: null }),

      'window.drag': done,
      'window.minimize': done,
      'window.toggleMaximize': done,
      'window.close': done,
      'window.resize': done,
      'shell.openUrl': (d: { url: string }) => {
        window.open(d.url, '_blank', 'noopener');
        return null;
      },
      'shell.openFolder': done,
      'clipboard.write': (d: { text: string }) => navigator.clipboard?.writeText(d.text).then(() => null, () => console.info('[Test-Brücke] Zwischenablage gesperrt:', d.text)),
      'files.upload': (d: { name?: string }) => ({ id: `file-${Date.now()}`, name: d?.name ?? 'datei' }),

      ...createServerMocks(this.scenario === 'full', (type, data) => this.emit(type, data))
    };
  }
}

export async function installMockBridge(): Promise<void> {
  const params = new URLSearchParams(location.search);
  const scenario = (params.get('mock') ?? 'full') as Scenario;
  const latency = Number(params.get('latency') ?? 250);
  await new MockBridge(['full', 'first', 'empty'].includes(scenario) ? scenario : 'full', Number.isFinite(latency) ? latency : 250).install();
}
