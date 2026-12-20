import { call, on, BridgeError } from '../bridge/bridge';
import { t, tr } from '../i18n';
import { copyText } from '../util/clipboard';
import type {
  AccountView,
  CrashEvent,
  InitData,
  InstanceSummary,
  JobInfo,
  LaunchPrompt,
  LauncherSettings,
  NotificationItem,
  Party,
  RunningJoin,
  SharedPackView,
  SocialState,
  UnreadChats,
  BlockedPlayer,
  TextRef,
  UiState,
  UpdateView
} from '../types';
import type { PageSearch } from './pageSearch.svelte';
import { shownAddress } from '../util/inviteAddress';

export type Page =
  | 'home'
  | 'instances'
  | 'instance'
  | 'instanceCreate'
  | 'modpacks'
  | 'localServers'
  | 'localServer'
  | 'skins'
  | 'screenshots'
  | 'stats'
  | 'console'
  | 'settings'
  | 'welcome'
  | 'welcomeBack';

export interface Route {
  page: Page;
  id?: string;
  tab?: string;
  sub?: string;
}

export interface Toast {
  id: number;
  text: string;
  kind: 'info' | 'error' | 'success';
  action?: { label: string; run: () => void };
}

class AppState {
  ready = $state(false);
  version = $state('');
  shortVersion = $state('');
  settings = $state<LauncherSettings | null>(null);
  ui = $state<UiState | null>(null);
  accounts = $state<AccountView[]>([]);
  instances = $state<InstanceSummary[]>([]);
  jobs = $state<Record<string, JobInfo>>({});
  unread = $state(0);
  notifications = $state<NotificationItem[]>([]);
  social = $state<SocialState>({ friends: [], inbox: [], me: null, available: false });
  party = $state<Party | null>(null);
  unreadChats = $state<UnreadChats>({ friends: {}, party: 0 });
  packs = $state<SharedPackView[]>([]);
  chat = $state<string | null>(null);
  blocked = $state<BlockedPlayer[] | null>(null);
  update = $state<UpdateView | null>(null);
  running = $state<string[]>([]);
  route = $state<Route>({ page: 'home' });
  history: Route[] = [];
  toasts = $state<Toast[]>([]);
  prompt = $state<LaunchPrompt | null>(null);
  crash = $state<CrashEvent | null>(null);
  serverCrash = $state<{ serverId: string; serverName: string; analysis: any } | null>(null);
  devAuth = $state(false);
  curseForge = $state(false);
  totalRamMb = $state(16384);
  axoModVersions = $state<string[]>([]);
  axoModByLoader = $state<Record<string, string[]>>({});

  axoVersionsFor(loader: string): string[] {
    return this.axoModByLoader[loader === 'quilt' ? 'fabric' : loader] ?? [];
  }

  consoleClearedAt = $state<Record<string, number>>({});
  presets = $state<Record<string, { from: string; to: string; angle: number }>>({});
  maximized = $state(false);
  dialog = $state<null | { kind: string; data?: any }>(null);
  paletteOpen = $state(false);
  pageSearch = $state.raw<PageSearch | null>(null);
  stageOverride = $state<string | null>(null);

  get activeAccount(): AccountView | undefined {
    return this.accounts.find((a) => a.active);
  }

  get activeJobs(): JobInfo[] {
    return Object.values(this.jobs).filter((j) => j.state === 'running');
  }

  get unreadMessages(): number {
    return Object.values(this.unreadChats.friends).reduce((sum, count) => sum + count, 0) + this.unreadChats.party;
  }

  jobFor(kind: string, subject?: string | null): JobInfo | undefined {
    return Object.values(this.jobs).find((j) => j.kind === kind && (subject === undefined || j.subject === subject) && j.state === 'running');
  }

  async init() {
    this.subscribe();
    const data = await call<InitData>('app.init');
    this.version = data.version;
    this.shortVersion = data.shortVersion;
    this.settings = data.settings;
    this.ui = data.state;
    this.accounts = data.accounts;
    this.unread = data.unread;
    this.update = data.update;
    this.devAuth = data.devAuth;
    this.curseForge = data.curseForge;
    this.totalRamMb = data.totalRamMb;
    this.axoModVersions = data.axoModVersions;
    this.axoModByLoader = data.axoModByLoader ?? { fabric: data.axoModVersions };
    this.presets = data.presets;
    this.running = data.running.map((r) => r.instanceId);
    for (const job of data.jobs) this.jobs[job.id] = job;
    applyAppearance(data.settings);
    if (!data.setupDone) {
      this.route = { page: 'welcome' };
    } else if (data.needsLogin && this.activeAccount) {
      this.route = { page: 'welcomeBack' };
    }
    this.ready = true;
    await this.refreshInstances();
    this.refreshSocial();
    this.refreshNotifications();
    this.refreshCommunity();
  }

  private subscribe() {
    on<UnreadChats>('chat.unread', (u) => (this.unreadChats = u));
    on<Party | null>('party.changed', (p) => (this.party = p));
    on('packs.changed', () => this.refreshPacks());
    on<{ target: string; id: string | null }>('app.navigate', (d) => this.openTarget(d.target, d.id));
    on<{ maximized: boolean }>('window.state', (s) => (this.maximized = s.maximized));
    on<JobInfo>('job.changed', (job) => {
      this.jobs[job.id] = job;
      if (job.state === 'failed' && job.error && job.kind !== 'launch') {
        this.toast(tr(job.error), 'error');
      }
      if (job.state !== 'running') {
        setTimeout(() => {
            delete this.jobs[job.id];
          }, 4000);
      }
    });
    on('instances.changed', () => this.refreshInstances());
    on('accounts.changed', (accounts: AccountView[] | null) => {
      if (Array.isArray(accounts)) {
        this.accounts = accounts;
      } else {
        call<AccountView[]>('accounts.list').then((a) => (this.accounts = a));
      }
    });
    on<LauncherSettings>('settings.changed', (s) => {
      this.settings = s;
      applyAppearance(s);
    });
    on<{ unread: number }>('notifications.changed', (d) => {
      this.unread = d.unread;
      this.refreshNotifications();
    });
    on<SocialState>('social.changed', (s) => (this.social = s));
    on<BlockedPlayer[]>('social.blocked', (b) => (this.blocked = b));
    on<UpdateView>('update.available', (u) => (this.update = u));
    on<{ instanceId: string }>('game.started', (d) => {
      if (!this.running.includes(d.instanceId)) {
        this.running = [...this.running, d.instanceId];
      }
    });
    on<{ instanceId: string }>('game.exited', (d) => (this.running = this.running.filter((id) => id !== d.instanceId)));
    on<CrashEvent>('game.crashed', (c) => (this.crash = c));
    on('server.crashed', (c: any) => (this.serverCrash = c));
    on<LaunchPrompt>('launch.prompt', (p) => (this.prompt = p));
    on<{ promptId: string }>('launch.promptClosed', (p) => {
      if (this.prompt?.promptId === p.promptId) {
        this.prompt = null;
      }
    });
    on<{ text: TextRef }>('toast', (d) => this.toast(tr(d.text)));
    on<{ address: string }>('discord.join', (d) => this.joinAddress(d.address));
    on<NotificationItem>('notification.open', (n) => this.openNotification(n));
    on('ingame.missingMods', (d: any) => (this.dialog = { kind: 'missingMods', data: d }));
  }

  async refreshInstances() {
    try {
      this.instances = await call<InstanceSummary[]>('instances.list');
    } catch (e) {
      this.error(e);
    }
  }

  async refreshSocial() {
    try {
      this.social = await call<SocialState>('social.state');
    } catch {
    }
  }

  async refreshCommunity() {
    try {
      this.party = await call<Party | null>('party.state');
      this.unreadChats = await call<UnreadChats>('chat.unread');
    } catch {
    }
    this.refreshPacks();
  }

  async refreshPacks() {
    try {
      this.packs = await call<SharedPackView[]>('packs.list');
    } catch {
    }
  }

  openTarget(target: string, id: string | null) {
    this.paletteOpen = false;
    if (target === 'chat') {
      this.dialog = null;
      this.chat = id ?? '';
    } else if (target === 'notifications' || target === 'update' || target === 'packs' || target === 'party') {
      this.dialog = { kind: target };
    } else if (target === 'instance' && id) {
      this.dialog = null;
      this.navigate({ page: 'instance', id });
    } else if (target === 'servers') {
      this.dialog = null;
      this.navigate({ page: 'localServers' });
    } else if (target === 'friends') {
      this.dialog = null;
      this.navigate({ page: 'home' });
    }
  }

  async refreshBlocked() {
    try {
      this.blocked = await call<BlockedPlayer[]>('social.blocked');
    } catch (e) {
      this.error(e);
    }
  }

  async refreshNotifications() {
    try {
      const r = await call<{ items: NotificationItem[]; unread: number }>('notifications.list');
      this.notifications = r.items;
      this.unread = r.unread;
    } catch {
    }
  }

  openNotification(n: NotificationItem) {
    const instanceId = n.data?.['instanceId'];
    if (typeof instanceId === 'string') {
      if (!this.instances.some((i) => i.id === instanceId)) {
        this.toast(t('instances.notFound'), 'error');
        return;
      }
      this.dialog = null;
      this.navigate({ page: 'instance', id: instanceId, tab: n.type === 'modUpdates' ? 'mods' : n.type === 'performanceDrop' ? 'settings' : 'overview' });
    } else if (n.type === 'chatMessage') {
      this.openTarget('chat', (n.data?.['chat'] as string) ?? null);
    } else if (n.type === 'packInvite' || n.type === 'packUpdate') {
      this.openTarget('packs', null);
    } else if (n.type === 'partyInvite') {
      this.openTarget('notifications', null);
    } else if (n.type === 'launcherUpdate') {
      this.dialog = { kind: 'update' };
    } else if (n.type === 'authExpired') {
      this.dialog = null;
      this.route = { page: 'welcomeBack' };
    } else if (typeof n.data?.['address'] === 'string') {
      this.dialog = null;
      this.joinAddress(n.data['address'] as string);
    } else {
      this.dialog = { kind: 'notifications' };
    }
  }

  navigate(route: Route) {
    this.history.push($state.snapshot(this.route) as Route);
    if (this.history.length > 30) {
      this.history.shift();
    }
    this.route = route;
  }

  back() {
    const previous = this.history.pop();
    this.route = previous ?? { page: 'home' };
  }

  private toastId = 1;

  toast(text: string, kind: Toast['kind'] = 'info', action?: Toast['action']) {
    const toast: Toast = { id: this.toastId++, text, kind, action };
    this.toasts = [...this.toasts, toast].slice(-4);
    setTimeout(() => this.dismissToast(toast.id), kind === 'error' ? 7000 : 4500);
  }

  dismissToast(id: number) {
    this.toasts = this.toasts.filter((t) => t.id !== id);
  }

  error(e: unknown) {
    if (e instanceof BridgeError) {
      if (e.text.code === 'errors.cancelled') {
        return;
      }
      this.toast(tr(e.text), 'error');
    } else {
      console.error(e);
      this.toast(String(e), 'error');
    }
  }

  async saveSettings(change: (s: LauncherSettings) => void) {
    if (!this.settings) {
      return;
    }
    const copy = $state.snapshot(this.settings) as LauncherSettings;
    change(copy);
    try {
      this.settings = await call<LauncherSettings>('settings.save', { settings: copy });
      applyAppearance(this.settings);
    } catch (e) {
      this.error(e);
    }
  }

  async completeSetup() {
    if (!this.settings?.setupDone) {
      this.settings = await call<LauncherSettings>('settings.completeSetup');
    }
  }

  async updateUiState(patch: Record<string, string | number | string[]>) {
    try {
      this.ui = await call<UiState>('state.update', patch);
    } catch (e) {
      this.error(e);
    }
  }

  async launch(instanceId: string, opts: { world?: string; server?: string } = {}) {
    if (opts.server && (await this.joinRunning(opts.server, undefined, instanceId))) {
      return;
    }
    try {
      await call('instances.launch', { id: instanceId, world: opts.world ?? null, server: opts.server ?? null });
    } catch (e) {
      this.error(e);
    }
  }

  // Läuft schon ein Spiel, wechselt es selbst auf den Server. false heißt: es läuft keins, also normal starten.
  private async joinRunning(address: string, name?: string, instanceId?: string): Promise<boolean> {
    if (instanceId ? !this.running.includes(instanceId) : this.running.length === 0) {
      return false;
    }
    try {
      const join = await call<RunningJoin | null>('games.join', { address, name: name ?? null, instanceId: instanceId ?? null });
      if (!join) {
        return false;
      }
      if (join.sent) {
        this.toast(t('launch.joinSent', { instance: join.name, server: name ?? shownAddress(address) }), 'success');
      } else {
        await copyText(join.address);
        this.toast(t('launch.joinManual', { instance: join.name, address: join.address }));
      }
    } catch (e) {
      this.error(e);
    }
    return true;
  }

  async joinAddress(address: string, name?: string) {
    if (await this.joinRunning(address, name)) {
      return;
    }
    const id = this.ui?.lastInstance ?? this.instances[0]?.id;
    if (!id) {
      this.toast(tr({ code: 'instances.notFound' }), 'error');
      return;
    }
    this.launch(id, { server: address });
  }
}

export const app = new AppState();

export function applyAppearance(settings: LauncherSettings | null) {
  if (!settings) {
    return;
  }
  const root = document.documentElement.style;
  root.setProperty('--accent-from', settings.appearance.accent.from);
  root.setProperty('--accent-to', settings.appearance.accent.to);
  root.setProperty('--accent-angle', `${settings.appearance.accent.angle}deg`);
}
