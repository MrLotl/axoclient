import type { ContentProject, Friend, LogLine, RemoteHost, SearchPage, ServerAddon, ServerAddonUpdate, ServerNameList, ServerPlayers, ServerSample, ServerView, SnapshotInfo, TunnelView } from '../../types';

type Handler = (data: any) => unknown;

export const friends: Friend[] = [
  { uuid: '853c80ef3c3749fdaa49938b674adae6', name: 'Alex', relation: 'friends', state: 'ingame', since: null, join: null },
  { uuid: '069a79f444e94726a5befca90e38aaf5', name: 'Notch', relation: 'friends', state: 'launcher', since: null, join: null },
  { uuid: '61699b2ed3274a019f1e0ea8c3f06bc6', name: 'Dinnerbone', relation: 'friends', state: 'offline', since: Date.now() - 3_600_000, join: null }
];

// Eine Dreiviertelstunde Verlauf mit einem Ruckler in der Mitte.
function samplesOf(count: number): ServerSample[] {
  return Array.from({ length: count }, (_, i) => {
    const players = i < 40 ? 0 : i < 110 ? 1 : i < 200 ? 3 : 2;
    const lag = i > 150 && i < 162;
    return {
      at: new Date(Date.now() - (count - 1 - i) * 10_000).toISOString(),
      memoryMb: Math.round(1500 + i * 2.2 + (i % 24) * 22),
      players,
      tps: players === 0 ? null : Math.min(20, lag ? 11 + (i % 5) : 19.4 + Math.sin(i / 7) * 0.8),
      lagMs: i === 151 ? 4200 : i === 157 ? 2600 : null
    };
  });
}

// Testdaten für lokale Server, Konsole und Sicherungspunkte.
export function createServerMocks(full: boolean, emit: (type: string, data?: unknown) => void): Record<string, Handler> {
  const started = new Date(Date.now() - 42 * 60 * 1000).toISOString();
  const base = (s: Partial<ServerView> & Pick<ServerView, 'id' | 'name' | 'software' | 'version' | 'port'>): ServerView => ({
    maxPlayers: 10,
    memoryMb: 4096,
    openToInternet: false,
    eulaAccepted: true,
    running: false,
    stopping: false,
    detached: false,
    onlinePlayers: 0,
    players: [],
    memoryUsedMb: null,
    startedAt: null,
    publicAddress: null,
    internetProblem: null,
    iconUrl: '',
    bannerUrl: null,
    gradientOnly: false,
    panoramaView: 0,
    modCount: null,
    totalUptimeSeconds: 0,
    ...s
  });

  const servers: ServerView[] = full
    ? [
        base({ id: 'survival', name: 'Survival mit Freunden', software: 'paper', version: '1.21.4', port: 25565, running: true, onlinePlayers: 2, players: ['Alex', 'Steve_'], memoryUsedMb: 2210, startedAt: started, totalUptimeSeconds: 86000 }),
        base({ id: 'kreativ', name: 'Kreativ', software: 'fabric', version: '1.21.1', port: 25566, modCount: 2, totalUptimeSeconds: 7200 }),
        base({ id: 'h1.vanilla', name: 'Dauerserver', software: 'paper', version: '1.21.4', port: 25565, running: true, onlinePlayers: 1, players: ['Alex'], memoryUsedMb: 1800, startedAt: started, totalUptimeSeconds: 912000, host: { id: 'h1', name: 'Hetzner-Server', address: '203.0.113.5' } })
      ]
    : [];

  // Auf dem Linux-Rechner fehlt die Bibliothek, im Survival-Server spielt schon jemand darüber.
  const tunnels: Record<string, string | null> = { survival: 'abcdefghijklmnopqrstuvwxyz'.repeat(2) + '.link.axoclient.app' };
  const open = new Set<string>();
  const tunnelOf = (id: string): TunnelView => {
    const online = !!tunnels[id] && !!servers.find((s) => s.id === id)?.running;
    return { supported: id !== 'h1.vanilla', address: tunnels[id] ?? null, online, friends: online && id === 'survival' ? 1 : 0, publicAddress: tunnels[id] && open.has(id) ? tunnels[id] : null };
  };

  const linux = { system: 'Debian GNU/Linux 13', defaultFolder: '/Minecraft-Server', memoryMb: 7900, autostart: true, version: '1.0.0' };
  const hosts: RemoteHost[] = full
    ? [
        { id: 'h1', name: 'Hetzner-Server', online: true, problem: null, address: '203.0.113.5', customAddress: null, info: linux },
        { id: 'h2', name: 'raspberrypi', online: false, problem: { code: 'remote.offline' }, address: '192.168.2.40', customAddress: null, info: null }
      ]
    : [];
  const names: ServerNameList = { available: full, domain: 'play.axoclient.app', max: 2, names: [] };
  const folders: Record<string, string[]> = { '/': ['etc', 'home', 'Minecraft-Server', 'opt', 'root', 'srv'], '/home': ['alex'], '/Minecraft-Server': [] };
  const foldersOf = (path: string | null) => {
    const at = path || '/';
    const names = folders[at] ?? [];
    return { path: at, parent: at === '/' ? null : at.slice(0, at.lastIndexOf('/')) || '/', folders: names.map((name) => ({ name, path: `${at === '/' ? '' : at}/${name}` })) };
  };

  const players: Record<string, ServerPlayers> = {
    'h1.vanilla': { whitelistOn: true, onlineMode: true, whitelist: [{ name: 'Alex', uuid: null, reason: null, created: null }], ops: [], banned: [] },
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
    'h1.vanilla': { ...defaults, motd: 'Dauerserver' },
    survival: { ...defaults, motd: 'Survival mit Freunden', difficulty: 'normal' },
    kreativ: { ...defaults, motd: 'Kreativ', gamemode: 'creative', pvp: 'false' }
  };

  const addons: Record<string, ServerAddon[]> = {
    'h1.vanilla': [],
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

  const propertyFiles: Record<string, string> = {};
  const propertyBackups: Record<string, { id: string; at: string; size: number; text: string }[]> = {};
  const propertiesDoc = (id: string) => {
    const extra = {
      'server-port': findServer(id).port, 'server-ip': '', 'max-players': findServer(id).maxPlayers, 'white-list': 'true', 'enforce-whitelist': 'true', 'level-name': 'world',
      'level-type': 'minecraft\\:normal', 'generate-structures': 'true', 'spawn-monsters': 'true', 'op-permission-level': 4, 'max-tick-time': 60000, 'network-compression-threshold': 256,
      'sync-chunk-writes': 'true', 'player-idle-timeout': 0, 'resource-pack': '', 'require-resource-pack': 'false', 'enable-rcon': 'false', 'rcon.port': 25575, 'rcon.password': '',
      'enable-query': 'false', 'query.port': 25565, 'bug-report-link': ''
    };
    const text = propertyFiles[id] ?? ['#Minecraft server properties', '#Sat Dec 19 12:00:00 CET 2026', ...Object.entries({ ...properties[id], ...extra }).map(([k, v]) => `${k}=${v}`), ''].join('\n');
    return { path: 'server.properties', format: 'properties', text, version: String(text.length), modified: started };
  };

  const configs: Record<string, { format: string; text: string }> = {
    'config/create/create-client.toml': { format: 'toml', text: '[client]\n#Show tooltips\ntooltips = true\n#Range: 1 ~ 10\nscale = 3\n' },
    'config/sodium-options.json': { format: 'json', text: '{\n  "quality": {\n    "weather": "FAST"\n  }\n}\n' }
  };
  const pluginConfigs: Record<string, { format: string; text: string }> = {
    'bukkit.yml': { format: 'yaml', text: 'settings:\n  allow-end: true\n  warn-on-overload: true\n  shutdown-message: Server closed\nspawn-limits:\n  monsters: 70\n  animals: 10\n' },
    'config/paper-global.yml': { format: 'yaml', text: 'packet-limiter:\n  all-packets:\n    action: KICK\n    interval: 7.0\n    max-packet-rate: 500.0\nwatchdog:\n  early-warning-delay: 10000\n' },
    'plugins/BlueMap/core.conf': { format: 'text', text: '# Anzahl Threads\nrender-thread-count: 1\n' },
    'plugins/EssentialsX/config.yml': {
      format: 'yaml',
      text: "# Farbe der Namen von OPs\nops-name-color: '4'\n\n# Sekunden zwischen zwei Teleports\nteleport-cooldown: 0\nteleport-safety: true\n\n# Diese Befehle sind abgeschaltet\ndisabled-commands:\n  - nick\n  - clear\n\nsethome-multiple:\n  # Homes je Rang\n  default: 3\n  vip: 5\n\nmotd: |\n  Willkommen\n  auf dem Server\n"
    }
  };
  const samples = samplesOf(270);
  const updates: Record<string, ServerAddonUpdate[]> = {
    survival: [
      { file: 'bluemap-5.5-paper.jar', name: 'BlueMap', oldVersion: '5.5', newVersion: '5.7', projectId: 'swbUV1cr', versionId: 'neu1', iconUrl: null },
      { file: 'EssentialsX-2.21.0.jar', name: 'EssentialsX', oldVersion: '2.21.0', newVersion: '2.21.2', projectId: 'hXiIvTyT', versionId: 'neu2', iconUrl: null }
    ]
  };
  const configDoc = (path: string) => ({ path, ...configs[path], version: String(configs[path].text.length), modified: started });

  return {
    'modConfig.list': () => Object.entries(configs).map(([path, c]) => ({ path, format: c.format, size: c.text.length, modified: started, modName: path.includes('create') ? 'Create' : 'Sodium', iconUrl: null })),
    'modConfig.read': (d: { path: string }) => configDoc(d.path),
    'modConfig.save': (d: { path: string; text: string }) => {
      configs[d.path].text = d.text;
      return configDoc(d.path);
    },
    'modConfig.search': (d: { query: string }) =>
      Object.entries(configs).flatMap(([path, c]) => c.text.split('\n').flatMap((text, i) => (text.toLowerCase().includes(d.query) ? [{ path, line: i + 1, text }] : []))),
    'modConfig.backups': () => [],
    'serverConfig.list': (d: { id: string }) => Object.entries(pluginConfigs).filter(() => d.id === 'survival').map(([path, c]) => ({ path, format: c.format, size: c.text.length, modified: started, modName: path.startsWith('plugins/') ? path.split('/')[1] : 'Paper', iconUrl: null })),
    'serverConfig.read': (d: { path: string }) => ({ path: d.path, format: pluginConfigs[d.path].format, text: pluginConfigs[d.path].text, version: String(pluginConfigs[d.path].text.length), modified: started }),
    'serverConfig.save': (d: { path: string; text: string }) => {
      pluginConfigs[d.path].text = d.text;
      return { path: d.path, format: pluginConfigs[d.path].format, text: d.text, version: String(d.text.length), modified: new Date().toISOString() };
    },
    'serverConfig.search': (d: { query: string }) =>
      Object.entries(pluginConfigs).flatMap(([path, c]) => c.text.split('\n').flatMap((text, i) => (text.toLowerCase().includes(d.query) ? [{ path, line: i + 1, text }] : []))),
    'serverConfig.backups': () => [],
    'localServers.performance': (d: { id: string }) => (d.id === 'survival' ? samples : []),
    'localServers.lanAddress': () => '192.168.178.20',
    'localServers.invite': async (d: { id: string; recipients: string[]; whitelist: boolean }) => {
      await wait(700);
      if (d.whitelist) {
        const added = friends.filter((f) => d.recipients.includes(f.uuid)).map((f) => ({ name: f.name, uuid: f.uuid, reason: null, created: null }));
        players[d.id].whitelist = [...players[d.id].whitelist.filter((p) => !added.some((a) => a.name === p.name)), ...added];
      }
      return null;
    },
    'localServers.tunnel': (d: { id: string }) => tunnelOf(d.id),
    'localServers.setTunnel': async (d: { id: string; enabled: boolean }) => {
      await wait(400);
      tunnels[d.id] = d.enabled ? `${'abcdefghijklmnopqrstuvwxyz'.repeat(2)}.link.axoclient.app` : null;
      emit('tunnels.changed');
      return tunnelOf(d.id);
    },
    'localServers.setTunnelPublic': async (d: { id: string; enabled: boolean }) => {
      await wait(300);
      if (d.enabled) {
        tunnels[d.id] ??= `${'abcdefghijklmnopqrstuvwxyz'.repeat(2)}.link.axoclient.app`;
        open.add(d.id);
      } else {
        open.delete(d.id);
      }
      emit('tunnels.changed');
      return tunnelOf(d.id);
    },
    'localServers.addonUpdates': async (d: { id: string }) => {
      await wait(500);
      return updates[d.id] ?? [];
    },
    'localServers.updateAddons': async (d: { id: string; updates: ServerAddonUpdate[] }) => {
      await wait(1200);
      for (const u of d.updates) {
        addons[d.id] = addons[d.id].map((a) => (a.file === u.file ? { ...a, version: u.newVersion } : a));
        updates[d.id] = updates[d.id].filter((x) => x.file !== u.file);
      }
      return addons[d.id];
    },
    'localServers.list': () => servers,
    'serverNames.list': () => structuredClone(names),
    'serverNames.set': async (d: { id: string; name: string }) => {
      await wait(900);
      const problem = d.name === 'hypixel' ? 'service.name_taken' : d.id === 'kreativ' && !open.has(d.id) ? 'serverNames.notOpen' : d.name === 'zu-hause' ? 'service.name_unreachable' : null;
      if (problem) {
        throw { code: problem };
      }
      const entry = { server: d.id, name: d.name, address: `${d.name}.${names.domain}`, ip: '203.0.113.5', port: 25565 };
      names.names = [...names.names.filter((n) => n.server !== d.id), entry];
      emit('serverNames.changed');
      return entry;
    },
    'serverNames.release': (d: { id: string }) => {
      names.names = names.names.filter((n) => n.server !== d.id);
      emit('serverNames.changed');
    },
    'remoteHosts.list': () => hosts,
    'remoteHosts.pair': async (d: { code: string }) => {
      await wait(700);
      if (d.code.startsWith('0000')) {
        throw { code: 'remote.codeUnknown' };
      }
      const host: RemoteHost = { id: `h${hosts.length + 1}`, name: 'mein-vserver', online: true, problem: null, address: '198.51.100.7', customAddress: null, info: { ...linux, autostart: false } };
      hosts.push(host);
      emit('remoteHosts.changed');
      return host;
    },
    'remoteHosts.update': (d: { id: string; name: string; address: string | null }) => {
      const host = hosts.find((h) => h.id === d.id)!;
      Object.assign(host, { name: d.name, customAddress: d.address, address: d.address ?? host.address });
      emit('remoteHosts.changed');
    },
    'remoteHosts.remove': (d: { id: string }) => {
      hosts.splice(hosts.findIndex((h) => h.id === d.id), 1);
      servers.splice(0, servers.length, ...servers.filter((s) => s.host?.id !== d.id));
      emit('remoteHosts.changed');
      emit('servers.changed');
    },
    'remote.folders': (d: { path: string | null }) => foldersOf(d.path),
    'remote.createFolder': (d: { path: string; name: string }) => {
      folders[d.path] = [...(folders[d.path] ?? []), d.name];
      return foldersOf(`${d.path === '/' ? '' : d.path}/${d.name}`);
    },
    'remote.autostart': (d: { host: string; enabled: boolean }) => {
      hosts.find((h) => h.id === d.host)!.info!.autostart = d.enabled;
      emit('remoteHosts.changed');
    },
    'localServers.start': (d: { id: string }) => {
      Object.assign(findServer(d.id), { running: true, startedAt: new Date().toISOString(), memoryUsedMb: 900 });
      emit('servers.changed');
      return 'job';
    },
    'localServers.stop': async (d: { id: string }) => {
      Object.assign(findServer(d.id), { stopping: true });
      emit('servers.changed');
      await wait(2500);
      Object.assign(findServer(d.id), { running: false, stopping: false, detached: false, startedAt: null, memoryUsedMb: null, players: [], onlinePlayers: 0 });
      emit('servers.changed');
      return null;
    },
    'localServers.versions': (d: { software: string }) =>
      (d.software === 'velocity' ? ['3.4.0', '3.3.0'] : ['1.21.11', '1.21.4', '1.21.1', '1.20.1']).map((version) => ({ version, stable: true })),
    'localServers.nextPort': () => 25567,
    'localServers.save': (d: Partial<Omit<ServerView, 'host'>> & { id: string | null; host?: string }) => {
      const at = hosts.find((h) => h.id === d.host);
      const server = d.id ? findServer(d.id) : base({ id: (at ? `${at.id}.` : '') + crypto.randomUUID(), host: at ? { id: at.id, name: at.name, address: at.address } : null, name: d.name!, software: d.software!, version: d.version!, port: d.port! });
      const { name, software, version, port, maxPlayers, memoryMb, openToInternet, eulaAccepted } = d;
      Object.assign(server, { name, software, version, port, maxPlayers, memoryMb, openToInternet, eulaAccepted });
      if (!d.id) {
        servers.push(server);
        players[server.id] = { whitelistOn: false, onlineMode: true, whitelist: [], ops: [], banned: [] };
        properties[server.id] = { ...defaults };
        addons[server.id] = [];
      }
      emit('servers.changed');
      return server;
    },
    'localServers.setBackdrop': (d: { id: string; gradientOnly: boolean; panoramaView: number }) => {
      Object.assign(findServer(d.id), { gradientOnly: d.gradientOnly, panoramaView: d.panoramaView, bannerUrl: null });
      emit('servers.changed');
      return null;
    },
    'localServers.propertiesFile': (d: { id: string }) => propertiesDoc(d.id),
    'localServers.savePropertiesFile': (d: { id: string; text: string }) => {
      propertyBackups[d.id] = [{ id: String(Date.now()), at: new Date().toISOString(), size: propertiesDoc(d.id).text.length, text: propertiesDoc(d.id).text }, ...(propertyBackups[d.id] ?? [])];
      propertyFiles[d.id] = d.text;
      return propertiesDoc(d.id);
    },
    'localServers.propertiesBackups': (d: { id: string }) => propertyBackups[d.id] ?? [],
    'localServers.restoreProperties': (d: { id: string; backup: string }) => {
      propertyFiles[d.id] = propertyBackups[d.id].find((b) => b.id === d.backup)!.text;
      return propertiesDoc(d.id);
    },
    'localServers.delete': (d: { id: string }) => {
      servers.splice(servers.indexOf(findServer(d.id)), 1);
      emit('servers.changed');
      return null;
    },
    'localServers.setImage': (d: { id: string; banner: boolean; base64: string | null }) => {
      const url = d.base64 ? `data:image/png;base64,${d.base64}` : null;
      Object.assign(findServer(d.id), d.banner ? { bannerUrl: url } : { iconUrl: url ?? '' });
      emit('servers.changed');
      return null;
    },
    'localServers.crashAction': (d: { id: string; action: string }) => {
      if (d.action === 'acceptEula') {
        findServer(d.id).eulaAccepted = true;
      }
      return null;
    },
    'games.join': (d: { address: string }) => ({ instanceId: 'main', name: 'Main', address: d.address, sent: !d.address.endsWith(':25566') }),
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
