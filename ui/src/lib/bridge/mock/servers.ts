import type { ContentProject, LogLine, SearchPage, ServerAddon, ServerPlayers, ServerView, SnapshotInfo } from '../../types';

type Handler = (data: any) => unknown;

// Testdaten für lokale Server, Konsole und Sicherungspunkte.
export function createServerMocks(full: boolean, emit: (type: string, data?: unknown) => void): Record<string, Handler> {
  const started = new Date(Date.now() - 42 * 60 * 1000).toISOString();
  const base = (s: Partial<ServerView> & Pick<ServerView, 'id' | 'name' | 'software' | 'version' | 'port'>): ServerView => ({
    maxPlayers: 10,
    memoryMb: 4096,
    openToInternet: false,
    eulaAccepted: true,
    running: false,
    onlinePlayers: 0,
    players: [],
    memoryUsedMb: null,
    startedAt: null,
    publicAddress: null,
    internetProblem: null,
    iconUrl: '',
    bannerUrl: null,
    modCount: null,
    totalUptimeSeconds: 0,
    ...s
  });

  const servers: ServerView[] = full
    ? [
        base({ id: 'survival', name: 'Survival mit Freunden', software: 'paper', version: '1.21.4', port: 25565, running: true, onlinePlayers: 2, players: ['Alex', 'Steve_'], memoryUsedMb: 2210, startedAt: started, totalUptimeSeconds: 86000 }),
        base({ id: 'kreativ', name: 'Kreativ', software: 'fabric', version: '1.21.1', port: 25566, modCount: 2, totalUptimeSeconds: 7200 })
      ]
    : [];

  const players: Record<string, ServerPlayers> = {
    survival: {
      whitelistOn: true,
      onlineMode: true,
      whitelist: [
        { name: 'Alex', uuid: '853c80ef-3c37-49fd-aa49-938b674adae6', reason: null, created: null },
        { name: 'Steve_', uuid: null, reason: null, created: null }
      ],
      ops: [{ name: 'Alex', uuid: '853c80ef-3c37-49fd-aa49-938b674adae6', reason: null, created: null }],
      banned: [{ name: 'Griefer42', uuid: null, reason: 'Hat das Rathaus angezündet', created: '2026-12-01 18:00:00 +0100' }]
    },
    kreativ: { whitelistOn: false, onlineMode: true, whitelist: [], ops: [], banned: [] }
  };

  const defaults = {
    motd: '',
    gamemode: 'survival',
    difficulty: 'easy',
    hardcore: 'false',
    pvp: 'true',
    'allow-flight': 'false',
    'allow-nether': 'true',
    'enable-command-block': 'false',
    'online-mode': 'true',
    'view-distance': '10',
    'simulation-distance': '10',
    'spawn-protection': '16',
    'level-seed': ''
  };
  const properties: Record<string, Record<string, string>> = {
    survival: { ...defaults, motd: 'Survival mit Freunden', difficulty: 'normal' },
    kreativ: { ...defaults, motd: 'Kreativ', gamemode: 'creative', pvp: 'false' }
  };

  const addons: Record<string, ServerAddon[]> = {
    survival: [
      { file: 'EssentialsX-2.21.0.jar', name: 'EssentialsX', enabled: true, size: 3_200_000, projectId: 'hXiIvTyT', version: '2.21.0', iconUrl: null },
      { file: 'bluemap-5.5-paper.jar', name: 'BlueMap', enabled: true, size: 12_400_000, projectId: 'swbUV1cr', version: '5.5', iconUrl: null },
      { file: 'OldPlugin.jar.disabled', name: 'OldPlugin', enabled: false, size: 120_000, projectId: null, version: null, iconUrl: null }
    ],
    kreativ: [
      { file: 'fabric-api-0.110.0+1.21.1.jar', name: 'Fabric API', enabled: true, size: 2_100_000, projectId: 'P7dR8mSH', version: '0.110.0', iconUrl: null },
      { file: 'lithium-fabric-0.14.3.jar', name: 'Lithium', enabled: true, size: 700_000, projectId: 'gvQqBUqZ', version: '0.14.3', iconUrl: null }
    ]
  };

  const catalog = [
    ['LuckPerms', 'Luck', 'Rechteverwaltung mit Gruppen, Web-Editor und Datenbank.', 9_800_000],
    ['WorldEdit', 'EngineHub', 'Bauen im großen Stil: Bereiche kopieren, füllen und formen.', 21_000_000],
    ['BlueMap', 'Blue', '3D-Weltkarte im Browser, die sich beim Spielen aktualisiert.', 2_400_000],
    ['EssentialsX', 'EssentialsX Team', 'Homes, Warps, Kits und über hundert praktische Befehle.', 5_600_000],
    ['Chunky', 'pop4959', 'Erzeugt Chunks im Voraus, damit Erkunden nicht ruckelt.', 3_100_000],
    ['GriefPrevention', 'RoboMWM', 'Grundstücke mit einer goldenen Schaufel schützen.', 1_200_000]
  ] as const;
  const ids = ['5hgplQaF', '1u6JkXh5', 'swbUV1cr', 'hXiIvTyT', 'fALzjamp', 'O4o4mKaq'];
  const tags = [['management'], ['utility'], ['utility', 'worldgen'], ['management', 'social'], ['optimization', 'worldgen'], ['management', 'game-mechanics']];

  const lines: LogLine[] = [
    '[12:01:02] [Server thread/INFO]: Starting minecraft server version 1.21.4',
    '[12:01:05] [Server thread/INFO]: Done (3.214s)! For help, type "help"',
    '[12:14:40] [Server thread/INFO]: Alex joined the game',
    '[12:20:11] [Server thread/WARN]: Can\'t keep up! Is the server overloaded?',
    '[12:22:03] [Server thread/INFO]: Steve_ joined the game'
  ].map((text, seq) => ({ seq, time: started, level: text.includes('WARN') ? 'warn' : 'info', thread: 'Server thread', text, stdErr: false }));

  const snapshots: Record<string, SnapshotInfo[]> = {
    main: [
      { file: '20261214-201500-auto.zip', label: '', reason: 'updates', createdAt: '2026-12-14T20:15:00+01:00', sizeBytes: 182_000_000, minecraft: '1.21.4', loader: 'fabric', modCount: 37 },
      { file: '20261201-180000.zip', label: 'Vor dem Shader-Test', reason: null, createdAt: '2026-12-01T18:00:00+01:00', sizeBytes: 176_000_000, minecraft: '1.21.4', loader: 'fabric', modCount: 35 }
    ]
  };

  const wait = (ms: number) => new Promise((r) => setTimeout(r, ms));
  const findServer = (id: string) => servers.find((s) => s.id === id)!;

  return {
    'localServers.list': () => servers,
    'localServers.start': (d: { id: string }) => {
      Object.assign(findServer(d.id), { running: true, startedAt: new Date().toISOString(), memoryUsedMb: 900 });
      emit('servers.changed');
      return 'job';
    },
    'localServers.stop': (d: { id: string }) => {
      Object.assign(findServer(d.id), { running: false, startedAt: null, memoryUsedMb: null, players: [], onlinePlayers: 0 });
      emit('servers.changed');
      return null;
    },
    'localServers.players': (d: { id: string }) => players[d.id],
    'localServers.playerAction': async (d: { id: string; action: string; name: string | null }) => {
      await wait(400);
      const p = players[d.id];
      const entry = { name: d.name ?? '', uuid: null, reason: null, created: null };
      const without = (list: typeof p.whitelist) => list.filter((x) => x.name.toLowerCase() !== (d.name ?? '').toLowerCase());
      switch (d.action) {
        case 'whitelistOn':
        case 'whitelistOff':
          p.whitelistOn = d.action === 'whitelistOn';
          break;
        case 'whitelistAdd':
          p.whitelist = [...without(p.whitelist), entry];
          break;
        case 'whitelistRemove':
          p.whitelist = without(p.whitelist);
          break;
        case 'op':
          p.ops = [...without(p.ops), entry];
          break;
        case 'deop':
          p.ops = without(p.ops);
          break;
        case 'ban':
          p.banned = [...without(p.banned), { ...entry, reason: 'Banned by an operator.' }];
          break;
        case 'pardon':
          p.banned = without(p.banned);
          break;
      }
      if (d.action === 'kick' || d.action === 'ban') {
        const s = findServer(d.id);
        s.players = s.players.filter((n) => n !== d.name);
        s.onlinePlayers = s.players.length;
        emit('servers.changed');
      }
      return p;
    },
    'localServers.properties': (d: { id: string }) => properties[d.id],
    'localServers.saveProperties': (d: { id: string; values: Record<string, string> }) => (properties[d.id] = { ...properties[d.id], ...d.values }),
    'localServers.addons': (d: { id: string }) => addons[d.id] ?? [],
    'localServers.searchAddons': async (d: { id: string; text: string; categories?: string[]; page: number; pageSize: number }): Promise<SearchPage> => {
      await wait(250);
      const picked = d.categories ?? [];
      const items: ContentProject[] = catalog
        .map(([title, author, description, downloads], i) => ({
          source: 'modrinth',
          id: ids[i],
          slug: title.toLowerCase(),
          title,
          author,
          description,
          iconUrl: null,
          imageUrl: null,
          downloads,
          categories: [...tags[i]],
          loaders: ['paper', 'spigot'],
          gameVersions: ['1.21.4'],
          updated: new Date(Date.now() - (i + 1) * 86_400_000 * 3).toISOString(),
          webUrl: `https://modrinth.com/plugin/${title.toLowerCase()}`
        }))
        .filter((p) => !d.text || p.title.toLowerCase().includes(d.text.toLowerCase()))
        .filter((p) => picked.every((c) => p.categories.includes(c)));
      return { items: items.slice(d.page * d.pageSize, (d.page + 1) * d.pageSize), total: items.length };
    },
    'localServers.installAddon': async (d: { id: string; projectId: string }) => {
      await wait(900);
      const i = ids.indexOf(d.projectId);
      const [title] = catalog[i];
      addons[d.id] = [...(addons[d.id] ?? []), { file: `${title}-1.0.jar`, name: title, enabled: true, size: 1_500_000, projectId: d.projectId, version: '1.0', iconUrl: null }];
      return addons[d.id];
    },
    'localServers.setAddonEnabled': (d: { id: string; file: string; enabled: boolean }) => {
      addons[d.id] = addons[d.id].map((a) =>
        a.file === d.file ? { ...a, enabled: d.enabled, file: d.enabled ? a.file.replace(/\.disabled$/, '') : `${a.file}.disabled` } : a
      );
      return addons[d.id];
    },
    'localServers.removeAddon': (d: { id: string; file: string }) => (addons[d.id] = addons[d.id].filter((a) => a.file !== d.file)),

    'console.sources': () => (full ? [{ key: 'server:survival', kind: 'server', id: 'survival', running: true, startedAt: started }] : []),
    'console.lines': () => (full ? lines : []),
    'console.copy': () => lines.map((l) => l.text).join('\n'),
    'console.share': async () => {
      await wait(600);
      return 'https://mclo.gs/Xb2kQ9a';
    },

    'snapshots.list': (d: { id: string }) => snapshots[d.id] ?? [],
    'snapshots.create': async (d: { id: string; label: string | null }) => {
      await wait(700);
      const now = new Date();
      const list = snapshots[d.id] ?? [];
      snapshots[d.id] = [
        { file: `${now.getTime()}.zip`, label: d.label ?? '', reason: null, createdAt: now.toISOString(), sizeBytes: 180_000_000, minecraft: '1.21.4', loader: 'fabric', modCount: 38 },
        ...list
      ];
      return snapshots[d.id];
    },
    'snapshots.restore': async (d: { id: string }) => {
      await wait(900);
      const now = new Date();
      snapshots[d.id] = [
        { file: `${now.getTime()}-auto.zip`, label: '', reason: 'restore', createdAt: now.toISOString(), sizeBytes: 181_000_000, minecraft: '1.21.4', loader: 'fabric', modCount: 38 },
        ...(snapshots[d.id] ?? [])
      ];
      return snapshots[d.id];
    },
    'snapshots.delete': (d: { id: string; file: string }) => (snapshots[d.id] = (snapshots[d.id] ?? []).filter((s) => s.file !== d.file))
  };
}
