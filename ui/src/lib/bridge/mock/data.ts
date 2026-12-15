import type {
  AccountView,
  ContentItem,
  ContentProject,
  ForeignLauncherView,
  Instance,
  InstanceSummary,
  LauncherSettings,
  LoaderType,
  PlaytimeOverview,
  ScreenshotInfo,
  ServerEntry,
  UiState,
  WorldInfo
} from '../../types';

export type Scenario = 'full' | 'first' | 'empty';

export function createRandom(seed: number) {
  let state = seed >>> 0;
  return () => {
    state = (state * 1664525 + 1013904223) >>> 0;
    return state / 4294967296;
  };
}

export const presets = {
  axo: { from: '#db2777', to: '#7c3aed', angle: 135 },
  mint: { from: '#0d9488', to: '#2563eb', angle: 135 },
  sunset: { from: '#ea580c', to: '#db2777', angle: 135 },
  midnight: { from: '#4f46e5', to: '#1e3a8a', angle: 135 }
};

export function createSettings(setupDone: boolean): LauncherSettings {
  return {
    formatVersion: 1,
    autostart: false,
    runInBackground: true,
    afterLaunch: 'minimize',
    game: { windowMode: 'window', windowSize: { w: 1280, h: 720 }, checkModsOnLaunch: true },
    defaults: { memoryMb: 4096, java: '' },
    sync: { enabled: true, keybinds: true, video: true, sound: true, controls: true, interface: true, servers: true, resourcePacks: false },
    integrations: { discordRpc: true, discordShow: 'always', friendJoinRelay: true, tablistIcon: true, streamerMode: false },
    social: { showOnline: true, allowJoin: true },
    appearance: {
      preset: 'axo',
      accent: { ...presets.axo },
      customGradients: [],
      waveOnStart: true,
      versionPanorama: true,
      stageMotion: true,
      whiteLogo: false,
      headerAccent: true,
      headerGlow: true,
      tintLogo: false,
      logoTint: '#7dd3fc',
      cardSize: 0.35,
      navLayout: 'top',
      sidebarCollapsed: false
    },
    notifications: { windowsToasts: true, quietWhilePlaying: true, invitesWhilePlaying: true, friendOnServerScope: 'active', types: {}, toastTypes: {} },
    updates: { auto: true, channel: 'stable', skippedVersion: null },
    setupDone
  };
}

export function createUiState(instances: InstanceSummary[]): UiState {
  return {
    lastInstance: instances[0]?.id ?? null,
    folders: [],
    views: { instances: 'grid', instancesSize: 0.4, instancesRecent: true, localServers: 'grid', modpacks: 'grid', content: 'grid', contentGridSize: 0.3, contentListSize: 0.2 },
    sort: { modpacks: 'popular', addMods: 'popular', instances: 'recent' },
    contentSource: { addMods: 'modrinth', modpacks: 'modrinth' },
    instanceOrder: instances.map((i) => i.id)
  };
}

export const account: AccountView = {
  uuid: '069a79f4-44e9-4726-a5be-fca90e38aaf5',
  name: 'Axolotl',
  type: 'microsoft',
  active: true,
  headUrl: '',
  needsLogin: false
};

const daysAgo = (days: number, hours = 0) => new Date(Date.now() - days * 86_400_000 - hours * 3_600_000).toISOString();

type Seed = { id: string; name: string; minecraft: string; loader: LoaderType; mods: number; hours: number; played: number | null };

const seeds: Seed[] = [
  { id: 'create', name: 'Create Projekt', minecraft: '1.20.1', loader: 'forge', mods: 157, hours: 148, played: 0 },
  { id: 'create-official', name: 'Create Projekt (Official)', minecraft: '1.20.1', loader: 'forge', mods: 162, hours: 3.6, played: 4 },
  { id: 'main', name: 'Main', minecraft: '1.21.4', loader: 'fabric', mods: 38, hours: 3.1, played: 9 },
  { id: 'vanilla', name: 'Vanilla', minecraft: '1.21.4', loader: 'vanilla', mods: 0, hours: 0, played: null }
];

export function createInstances(): InstanceSummary[] {
  return seeds.map((s, i) => ({
    id: s.id,
    name: s.name,
    minecraftVersion: s.minecraft,
    loader: s.loader,
    loaderVersion: s.loader === 'vanilla' ? null : s.loader === 'fabric' ? '0.16.10' : '47.3.0',
    iconUrl: '',
    bannerUrl: null,
    hasIcon: false,
    lastPlayed: s.played === null ? null : daysAgo(s.played, 2),
    totalSeconds: Math.round(s.hours * 3600),
    running: false,
    modCount: s.mods,
    createdAt: daysAgo(60 - i * 10),
    modLock: i === 1 ? 'pack' : 'off',
    artSeed: s.id,
    gradientOnly: false,
    panoramaView: 0
  }));
}

export function toInstance(summary: InstanceSummary): Instance {
  return {
    id: summary.id,
    name: summary.name,
    minecraft: { version: summary.minecraftVersion, type: 'release' },
    loader: { type: summary.loader, version: summary.loaderVersion },
    memoryMb: summary.modCount > 100 ? 8192 : null,
    javaArgs: '',
    images: { icon: null, banner: null, bannerAuto: true },
    origin: summary.id === 'create-official' ? { type: 'modpack', source: 'modrinth', versionName: '2.4.1' } : { type: 'empty' },
    createdAt: summary.createdAt,
    axoMod: summary.loader === 'fabric',
    syncSettings: true,
    modLock: { level: summary.modLock, packMods: summary.modLock === 'pack' ? ['create.jar'] : [] }
  };
}

const modNames = [
  'Create', 'JEI', 'Sodium', 'Iris Shaders', 'Lithium', 'Farmer’s Delight', 'Applied Energistics 2', 'Waystones', 'Xaero’s Minimap', 'Jade',
  'Mouse Tweaks', 'AppleSkin', 'Botania', 'Supplementaries', 'Chipped', 'Storage Drawers', 'Biomes O’ Plenty', 'Quark', 'Patchouli', 'Curios API',
  'Architectury API', 'Cloth Config', 'FerriteCore', 'ModernFix', 'EMI', 'Sophisticated Backpacks', 'Tinkers’ Construct', 'Immersive Engineering', 'Mekanism', 'Thermal Expansion'
];

export function createContent(instanceId: string, type: string, count: number): ContentItem[] {
  const random = createRandom(instanceId.length * 97 + type.length);
  const names = type === 'mod' ? modNames : type === 'resourcePack' ? ['Faithful 32x', 'Fresh Animations', 'Stay True', 'Better Leaves'] : ['Complementary Reimagined', 'BSL Shaders'];
  const total = type === 'mod' ? Math.min(count, 60) : names.length;
  return Array.from({ length: total }, (_, i) => {
    const base = names[i % names.length];
    const name = i < names.length ? base : `${base} Addon ${Math.floor(i / names.length)}`;
    return {
      file: `${name.toLowerCase().replace(/[^a-z0-9]+/g, '-')}.jar`,
      name,
      version: `${1 + Math.floor(random() * 5)}.${Math.floor(random() * 10)}.${Math.floor(random() * 20)}`,
      enabled: random() > 0.08,
      source: random() > 0.15 ? 'modrinth' : 'local',
      projectId: `p${i}`,
      versionId: `v${i}`,
      iconUrl: null,
      author: ['simibubi', 'mezz', 'jellysquid3', 'CaffeineMC', 'vectorwing'][i % 5],
      size: Math.round(80_000 + random() * 9_000_000),
      addedAt: daysAgo(Math.floor(random() * 90)),
      locked: false,
      modLocked: false,
      previousVersion: null
    };
  });
}

export function createProjects(kind: string, page: number, size: number, query: string): ContentProject[] {
  const random = createRandom(page * 31 + kind.length + query.length);
  return Array.from({ length: size }, (_, i) => {
    const title = query ? `${query} ${page * size + i + 1}` : `${['Ultra', 'Better', 'Simple', 'Epic', 'Cozy'][i % 5]} ${['Mobs', 'Biomes', 'Storage', 'Tech', 'Magic', 'Farming'][(i + page) % 6]}`;
    return {
      source: 'modrinth',
      id: `proj-${page}-${i}`,
      slug: `proj-${page}-${i}`,
      title,
      author: ['Kai', 'Lena', 'Mo', 'Ari'][i % 4],
      description: 'Ein Beispielprojekt aus der Test-Brücke mit einer etwas längeren Beschreibung, damit zwei Zeilen gefüllt werden.',
      iconUrl: null,
      imageUrl: null,
      downloads: Math.round(random() * 40_000_000),
      categories: ['adventure', 'technology', 'decoration'].slice(0, 1 + (i % 3)),
      loaders: ['fabric', 'forge'],
      gameVersions: ['1.20.1', '1.21.4'],
      updated: daysAgo(Math.floor(random() * 40)),
      webUrl: 'https://modrinth.com'
    };
  });
}

export function createWorlds(instanceId: string): WorldInfo[] {
  const random = createRandom(instanceId.length * 13);
  const names = ['New World', 'Survival mit Freunden', 'Creative Test', 'Hardcore #3', 'Skyblock', 'Redstone Labor', 'Bauprojekt', 'Insel', 'Nether Hub'];
  return names.map((name, i) => ({
    folder: name.replace(/\s+/g, '_'),
    name,
    gameMode: i === 2 ? 'creative' : 'survival',
    hardcore: i === 3,
    cheats: i === 2,
    version: '1.20.1',
    lastPlayed: daysAgo(i * 3),
    sizeBytes: Math.round(4_000_000 + random() * 80_000_000),
    iconUrl: null
  }));
}

export function createServers(): ServerEntry[] {
  return [
    { index: 0, name: 'Minecraft Server', address: 'play.example.net', iconUrl: null, acceptTextures: true },
    { index: 1, name: 'Freunde SMP', address: '10.101.1.20', iconUrl: null, acceptTextures: true },
    { index: 2, name: 'Hypixel', address: 'mc.hypixel.net', iconUrl: null, acceptTextures: false }
  ];
}

export function createScreenshots(instances: InstanceSummary[]): ScreenshotInfo[] {
  const shots: ScreenshotInfo[] = [];
  instances.slice(0, 3).forEach((instance, n) => {
    for (let i = 0; i < 6; i++) {
      const taken = daysAgo(n * 2 + Math.floor(i / 3), i);
      shots.push({
        file: `${taken.slice(0, 10)}_${n}${i}.png`,
        takenAt: taken,
        sizeBytes: 2_400_000,
        url: '',
        width: 1920,
        height: 1080,
        instanceId: instance.id,
        instanceName: instance.name
      });
    }
  });
  return shots;
}

const key = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

export function createDays(seed: number, activeFromDaysAgo = 55): Record<string, number> {
  const random = createRandom(seed);
  const days: Record<string, number> = {};
  for (let i = 0; i < activeFromDaysAgo; i++) {
    if (random() < 0.62) {
      const d = new Date();
      d.setDate(d.getDate() - i);
      days[key(d)] = Math.round(600 + random() * 5 * 3600);
    }
  }
  return days;
}

export function createPlaytime(instances: InstanceSummary[]): PlaytimeOverview {
  const days = createDays(7);
  const values = Object.values(days);
  const total = values.reduce((a, b) => a + b, 0);
  const sumSince = (n: number) => Object.entries(days).filter(([k]) => Date.now() - new Date(k).getTime() < n * 86_400_000).reduce((a, [, v]) => a + v, 0);
  return {
    totalSeconds: total,
    last7DaysSeconds: sumSince(7),
    last30DaysSeconds: sumSince(30),
    activeDays: values.length,
    currentStreak: 1,
    longestStreak: 16,
    firstPlayed: daysAgo(54),
    days,
    weekdays: [3, 4, 3.5, 3.4, 6, 6.2, 6].map((h) => h * 3600 * 4),
    instances: instances.filter((i) => i.totalSeconds > 0).map((i) => ({ id: i.id, name: i.name, totalSeconds: i.totalSeconds, last30DaysSeconds: Math.round(i.totalSeconds * 0.8), yearSeconds: i.totalSeconds, lastPlayed: i.lastPlayed })),
    places: [
      { kind: 'server', id: 'play.example.net', name: 'Minecraft Server', instanceId: 'create', instanceName: 'Create Projekt', seconds: 141 * 3600, lastPlayed: daysAgo(0) },
      { kind: 'server', id: 'play.example.net', name: 'Minecraft Server', instanceId: 'main', instanceName: 'Main', seconds: 2.7 * 3600, lastPlayed: daysAgo(9) },
      { kind: 'world', id: 'New_World', name: 'New World', instanceId: 'create', instanceName: 'Create Projekt', seconds: 2.3 * 3600, lastPlayed: daysAgo(12) },
      { kind: 'server', id: '10.101.1.20', name: '10.101.1.20', instanceId: 'create-official', instanceName: 'Create Projekt (Official)', seconds: 13 * 60, lastPlayed: daysAgo(4) }
    ],
    year: {
      year: new Date().getFullYear(),
      seconds: total,
      activeDays: values.length,
      topInstanceId: 'create',
      topInstanceName: 'Create Projekt',
      topInstanceSeconds: 148 * 3600,
      topMonth: new Date().getMonth() + 1,
      topMonthSeconds: Math.round(total * 0.7),
      bestDay: key(new Date(Date.now() - 25 * 86_400_000)),
      bestDaySeconds: 12 * 3600
    }
  };
}

export function createForeignLaunchers(): ForeignLauncherView[] {
  const foreign = (id: string, name: string, loader: LoaderType, minecraft: string, mods: number, worlds: number) => ({
    id,
    name,
    loader,
    minecraftVersion: minecraft,
    loaderVersion: null,
    worlds,
    mods,
    shared: false,
    modrinthMods: Math.round(mods * 0.8),
    hint: null,
    problem: null
  });
  return [
    { id: 'curseforge', name: 'CurseForge', installed: true, problem: null, instances: [foreign('cf-1', 'All the Mods 9', 'neoforge', '1.21.1', 412, 3), foreign('cf-2', 'Better MC', 'fabric', '1.20.1', 230, 1)] },
    { id: 'modrinth', name: 'Modrinth App', installed: true, problem: null, instances: [foreign('mr-1', 'Fabulously Optimized', 'fabric', '1.21.4', 64, 2)] },
    { id: 'vanilla', name: 'Minecraft Launcher', installed: true, problem: null, instances: [foreign('vl-1', 'Neueste Version', 'vanilla', '1.21.4', 0, 5)] },
    { id: 'prism', name: 'Prism Launcher', installed: false, problem: null, instances: [] }
  ];
}

export const minecraftVersions = ['1.21.4', '1.21.3', '1.21.1', '1.21', '1.20.6', '1.20.4', '1.20.1', '1.19.4', '1.19.2', '1.18.2', '1.16.5', '1.12.2'];
