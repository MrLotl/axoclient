
export interface TextRef {
  code: string;
  params?: Record<string, unknown> | null;
}

export type LoaderType = 'vanilla' | 'fabric' | 'forge' | 'neoforge' | 'quilt';
export type ModLockLevel = 'off' | 'pack' | 'full';
export type VersionType = 'release' | 'snapshot' | 'old';
export type ContentType = 'mod' | 'resourcePack' | 'shaderPack';
export type ContentSource = 'modrinth' | 'curseforge' | 'local' | 'friend' | 'axoclient';
export type ProjectKind = 'mod' | 'resourcePack' | 'shaderPack' | 'modpack';
export type SearchSort = 'popular' | 'relevance' | 'newest' | 'updated';

export interface AccentGradient {
  from: string;
  to: string;
  angle: number;
}

export interface CustomGradient extends AccentGradient {
  id: string;
}

export interface LauncherSettings {
  formatVersion: number;
  autostart: boolean;
  runInBackground: boolean;
  afterLaunch: 'open' | 'minimize' | 'hide' | 'close';
  game: { windowMode: 'window' | 'maximized' | 'fullscreen'; windowSize: { w: number; h: number }; checkModsOnLaunch: boolean };
  defaults: { memoryMb: number; java: string };
  sync: { enabled: boolean; keybinds: boolean; video: boolean; sound: boolean; controls: boolean; interface: boolean; servers: boolean; resourcePacks: boolean };
  integrations: { discordRpc: boolean; discordShow: 'always' | 'playing'; friendJoinRelay: boolean; tablistIcon: boolean; streamerMode: boolean };
  social: { showOnline: boolean; allowJoin: boolean };
  appearance: { preset: string; accent: AccentGradient; customGradients: CustomGradient[]; waveOnStart: boolean; versionPanorama: boolean; stageMotion: boolean; whiteLogo: boolean; headerAccent: boolean; headerGlow: boolean; tintLogo: boolean; logoTint: string; cardSize: number; navLayout: 'top' | 'side'; sidebarCollapsed?: boolean };
  notifications: {
    windowsToasts: boolean;
    quietWhilePlaying: boolean;
    invitesWhilePlaying: boolean;
    friendOnServerScope: 'active' | 'all';
    types: Record<string, boolean>;
    toastTypes: Record<string, boolean>;
  };
  updates: { auto: boolean; channel: 'stable' | 'beta'; skippedVersion?: string | null };
  setupDone: boolean;
}

export interface KeyConflict {
  key: string;
  bindings: { option: string; action: string; owner: string }[];
}

export interface InstanceFolder {
  id: string;
  name: string;
  collapsed: boolean;
  instances: string[];
}

export interface UiState {
  lastInstance: string | null;
  folders: InstanceFolder[];
  views: {
    instances: 'grid' | 'list';
    instancesSize: number;
    instancesRecent: boolean;
    localServers: 'grid' | 'list';
    modpacks: 'grid' | 'list';
    content: 'grid' | 'list';
    contentGridSize: number;
    contentListSize: number;
  };
  sort: { modpacks: SearchSort; addMods: SearchSort; instances: InstanceSort };
  contentSource: { addMods: string; modpacks: string };
  instanceOrder: string[];
}

export type InstanceSort = 'recent' | 'name' | 'playtime' | 'mods' | 'custom';

export interface AccountView {
  uuid: string;
  name: string;
  type: 'microsoft' | 'dev';
  active: boolean;
  headUrl: string;
  needsLogin: boolean;
}

export interface InstanceSummary {
  id: string;
  name: string;
  minecraftVersion: string;
  loader: LoaderType;
  loaderVersion: string | null;
  iconUrl: string;
  bannerUrl: string | null;
  hasIcon: boolean;
  lastPlayed: string | null;
  totalSeconds: number;
  running: boolean;
  modCount: number;
  createdAt: string;
  modLock: ModLockLevel;
  artSeed: string;
  gradientOnly: boolean;
  panoramaView: number;
}

export interface Instance {
  id: string;
  name: string;
  minecraft: { version: string; type: VersionType };
  loader: { type: LoaderType; version: string | null };
  memoryMb: number | null;
  javaArgs: string;
  images: { icon: string | null; banner: string | null; bannerAuto: boolean };
  origin: { type: 'empty' | 'copy' | 'import' | 'modpack'; source?: string; projectId?: string; versionId?: string; versionName?: string };
  createdAt: string;
  axoMod: boolean;
  syncSettings: boolean;
  modLock: { level: ModLockLevel; packMods: string[] };
}

export interface InstanceDetails {
  instance: Instance;
  summary: InstanceSummary;
  worlds: number;
  axoModSupported: boolean;
  effectiveMemoryMb: number;
}

export interface ActivityLog {
  totalSeconds: number;
  firstPlayed: string | null;
  lastPlayed: string | null;
  lastSessionSeconds: number;
  days: Record<string, number>;
}

export interface DatapackItem {
  file: string;
  name: string;
  version: string | null;
  enabled: boolean;
  isFolder: boolean;
  source: ContentSource;
  projectId: string | null;
  iconUrl: string | null;
  author: string | null;
  size: number;
}

export interface ContentItem {
  file: string;
  name: string;
  version: string | null;
  enabled: boolean;
  source: ContentSource;
  projectId: string | null;
  versionId: string | null;
  iconUrl: string | null;
  author: string | null;
  size: number;
  addedAt: string;
  locked: boolean;
  modLocked: boolean;
  previousVersion: string | null;
}

export interface ContentProject {
  source: string;
  id: string;
  slug: string;
  title: string;
  author: string;
  description: string;
  iconUrl: string | null;
  imageUrl: string | null;
  downloads: number;
  categories: string[];
  loaders: string[];
  gameVersions: string[];
  updated: string | null;
  webUrl: string;
}

export interface SearchPage {
  items: ContentProject[];
  total: number;
}

export interface ContentFile {
  url: string;
  fileName: string;
  sha1: string | null;
  sha512: string | null;
  size: number;
  primary: boolean;
}

export interface ContentVersion {
  source: string;
  id: string;
  projectId: string;
  name: string;
  versionNumber: string;
  channel: string;
  published: string;
  gameVersions: string[];
  loaders: string[];
  files: ContentFile[];
  dependencies: { projectId: string | null; versionId: string | null; kind: string }[];
  changelog: string | null;
}

export interface ContentUpdate {
  type: ContentType;
  file: string;
  name: string;
  currentVersion: string | null;
  newVersion: string;
  newVersionId: string;
  source: string;
  projectId: string;
  iconUrl: string | null;
}

export interface WorldInfo {
  folder: string;
  name: string;
  gameMode: string;
  hardcore: boolean;
  cheats: boolean;
  version: string | null;
  lastPlayed: string | null;
  sizeBytes: number;
  iconUrl: string | null;
}

export interface SnapshotInfo {
  file: string;
  label: string;
  reason: 'updates' | 'version' | 'modpack' | 'restore' | null;
  createdAt: string;
  sizeBytes: number;
  minecraft: string;
  loader: string;
  modCount: number;
}

export interface BackupInfo {
  file: string;
  world: string;
  createdAt: string;
  sizeBytes: number;
}

export interface ServerEntry {
  index: number;
  name: string;
  address: string;
  iconUrl: string | null;
  acceptTextures: boolean;
}

export interface ServerStatus {
  online: boolean;
  players: number;
  maxPlayers: number;
  motd: string;
  latencyMs: number | null;
  favicon: string | null;
  version: string | null;
}

export interface ScreenshotInfo {
  file: string;
  takenAt: string;
  sizeBytes: number;
  url: string;
  width: number | null;
  height: number | null;
  instanceId: string;
  instanceName: string;
  fromUuid?: string | null;
  fromName?: string | null;
}

export type JobState = 'running' | 'succeeded' | 'failed' | 'cancelled';

export interface JobInfo {
  id: string;
  kind: string;
  title: TextRef;
  state: JobState;
  progress: number | null;
  status: TextRef | null;
  error: TextRef | null;
  subject: string | null;
}

export type Severity = 'ok' | 'autoFix' | 'warning' | 'blocker';

export interface IssueView {
  id: string;
  severity: Severity;
  message: TextRef;
  detail: TextRef | null;
  actions: { id: string; label: TextRef; primary: boolean }[];
  canSilence: boolean;
  canStartAnyway: boolean;
}

export interface LaunchPrompt {
  promptId: string;
  instanceId: string;
  phase: string;
  issues: IssueView[];
}

export interface CrashAnalysis {
  knownCause: boolean;
  cause: TextRef;
  ruleId: string | null;
  actions: string[];
  suspects: { file: string; name: string; canRollback: boolean }[];
  recentlyAdded: { file: string; name: string; canRollback: boolean }[];
  configFile: string | null;
  crashReportFile: string | null;
  exitCode: number;
  workingState?: WorkingStateInfo | null;
}

export interface WorkingStateInfo {
  savedAt: string;
  differs: boolean;
  added: string[];
  removed: string[];
  changed: string[];
  undoSavedAt: string | null;
}

export interface CrashEvent {
  instanceId: string;
  instanceName: string;
  analysis: CrashAnalysis;
}

export interface LogLine {
  seq: number;
  time: string;
  level: 'info' | 'warn' | 'error' | 'debug';
  thread: string;
  text: string;
  stdErr: boolean;
}

export type ServerSoftware = 'vanilla' | 'paper' | 'fabric' | 'velocity';

export interface RunningJoin {
  instanceId: string;
  name: string;
  sent: boolean;
  // Zum Einfügen in Minecraft.
  address: string;
}

export interface ServerView {
  id: string;
  name: string;
  software: ServerSoftware;
  version: string;
  port: number;
  maxPlayers: number;
  memoryMb: number;
  openToInternet: boolean;
  eulaAccepted: boolean;
  running: boolean;
  stopping: boolean;
  detached: boolean;
  onlinePlayers: number;
  players: string[];
  memoryUsedMb: number | null;
  startedAt: string | null;
  publicAddress: string | null;
  internetProblem: TextRef | null;
  iconUrl: string;
  bannerUrl: string | null;
  gradientOnly: boolean;
  panoramaView: number;
  modCount: number | null;
  totalUptimeSeconds: number;
  // Fehlt bei Servern auf diesem PC.
  host?: { id: string; name: string; address: string | null } | null;
}

export interface TunnelView {
  supported: boolean;
  address: string | null;
  online: boolean;
  friends: number;
  // Für alle, die den Namen kennen. Ältere Server-Programme kennen das nicht.
  publicAddress?: string | null;
}

export interface ServerNameList {
  available: boolean;
  domain: string | null;
  max: number;
  names: { server: string; name: string; address: string; ip: string; port: number; tunnel?: string | null }[];
}

export interface RemoteHost {
  id: string;
  name: string;
  online: boolean;
  problem: TextRef | null;
  address: string | null;
  customAddress: string | null;
  info: {
    system: string;
    defaultFolder: string;
    memoryMb: number;
    autostart: boolean | null;
    version: string;
  } | null;
}

export interface HostFolders {
  path: string;
  parent: string | null;
  folders: { name: string; path: string }[];
}

export interface ServerPlayerEntry {
  name: string;
  uuid: string | null;
  reason: string | null;
  created: string | null;
}

export interface ServerPlayers {
  whitelistOn: boolean;
  onlineMode: boolean;
  whitelist: ServerPlayerEntry[];
  ops: ServerPlayerEntry[];
  banned: ServerPlayerEntry[];
}

export interface ServerAddon {
  file: string;
  name: string;
  enabled: boolean;
  size: number;
  projectId: string | null;
  version: string | null;
  iconUrl: string | null;
}

export interface ServerAddonUpdate {
  file: string;
  name: string;
  oldVersion: string;
  newVersion: string;
  projectId: string;
  versionId: string;
  iconUrl: string | null;
}

export interface ServerSample {
  at: string;
  memoryMb: number;
  players: number;
  tps: number | null;
  lagMs: number | null;
}

export type Relation = 'friends' | 'pending' | 'incoming';
export type PresenceState = 'offline' | 'launcher' | 'ingame';

export interface Friend {
  uuid: string;
  name: string;
  relation: Relation;
  state: PresenceState;
  since: number | null;
  join: string | null;
}

export interface RecipePreview {
  kind: 'instance' | 'mod' | 'server' | 'pack' | 'screenshot';
  title: string;
  sender: { uuid: string; name: string };
  security: ChatSecurity;
  minecraft: string | null;
  loader: string | null;
  loaderVersion: string | null;
  content: { type: string; source: string; projectId: string; versionId: string; name: string; iconUrl: string | null; webUrl: string | null; pack: boolean; known: boolean }[];
  servers: { name: string; address: string }[];
  includesOptions: boolean;
  modLock: string | null;
  note: string | null;
  image?: string | null;
}

export interface InboxItem {
  id: string;
  sender: { uuid: string; name: string };
  kind: 'instance' | 'mod' | 'server' | 'invite' | 'screenshot';
  title: string;
  created: number;
  expires: number;
}

export interface BlockedPlayer {
  uuid: string;
  name: string;
  created: number;
}

export interface SocialState {
  friends: Friend[];
  inbox: InboxItem[];
  me: { uuid: string; name: string; role: string } | null;
  available: boolean;
  hidden?: boolean;
}

export type ChatSecurity = 'encrypted' | 'unverified' | 'unreadable' | 'plain';

export interface ChatMessage {
  id: number;
  sender: string;
  name: string;
  text: string;
  created: number;
  security: ChatSecurity;
}

export interface ReleaseInfo {
  id: number;
  version: string;
  beta: boolean;
  created: number;
  url: string;
}

export interface ReleaseState {
  configured: boolean;
  repo: string | null;
  branch: string | null;
  stable: ReleaseInfo | null;
  beta: ReleaseInfo | null;
  promotable: ReleaseInfo | null;
  next: { patch: string; minor: string; major: string } | null;
  runs: { id: number; title: string; status: string; conclusion: string | null; created: number; url: string }[] | null;
}

export interface TotpStatus {
  configured: boolean;
  elevatedUntil: number | null;
  lockedUntil: number | null;
}

export interface TotpSetup {
  secret: string;
  uri: string;
  qr: string | null;
}

export interface UnreadChats {
  friends: Record<string, number>;
  party: number;
}

export interface Party {
  id: string;
  leader: string;
  address: string | null;
  minecraft: string | null;
  members: { uuid: string; name: string }[];
  invited: { uuid: string; name: string }[];
}

export interface SharedPackView {
  pack: {
    id: string;
    owner: { uuid: string; name: string };
    name: string;
    revision: number;
    note: string | null;
    updated: number;
    role: 'owner' | 'invited' | 'subscribed';
    installed: number;
    members: { uuid: string; name: string; state: 'invited' | 'subscribed'; revision: number }[];
  };
  instanceId: string | null;
  installed: number;
}

export interface FriendProfile {
  since: number;
  together: number;
  last: number | null;
  servers: { address: string; seconds: number }[];
}

export interface DeviceEntry {
  id: string;
  name: string | null;
  created: number;
  used: number;
  current: boolean;
}

export interface PlayerReport {
  id: string;
  reporter: { uuid: string; name: string };
  target: { uuid: string; name: string };
  kind: string;
  text: string | null;
  messages: { fromTarget: boolean; text: string; created: number }[];
  created: number;
}

export interface BanEntry {
  uuid: string;
  name: string;
  reason: string | null;
  until: number | null;
  created: number;
}

export interface AdminLogEntry {
  id: number;
  actor: string;
  action: string;
  target: string | null;
  detail: string | null;
  created: number;
}

export interface CapeSubmission {
  id: string;
  ownerUuid: string;
  ownerName: string;
  name: string;
  url: string;
  created: number;
}

export interface NotificationItem {
  id: string;
  type: string;
  text: TextRef;
  created: string;
  read: boolean;
  data: Record<string, unknown> | null;
  fromService: boolean;
}

export type SkinModel = 'classic' | 'slim';

export interface SkinView {
  id: string;
  name: string;
  model: SkinModel;
  origin: 'upload' | 'player' | 'mojang';
  player: string | null;
  url: string;
  active: boolean;
}

export interface MojangProfile {
  uuid: string;
  name: string;
  skinUrl: string | null;
  model: SkinModel;
  capes: { id: string; alias: string; active: boolean; url: string | null }[];
}

export interface CapeView {
  id: string;
  name: string;
  resolution: string;
  source: 'editor' | 'upload';
  status: 'local' | 'pending' | 'approved' | 'rejected';
  reason: string | null;
  url: string;
  active: boolean;
  hasEditState: boolean;
}

export interface OfficialCape {
  id: string;
  name: string;
  url: string;
  active: boolean;
}

export interface UpdateView {
  version: string;
  sizeBytes: number;
  notes: string | null;
  downloaded: boolean;
}

export interface DiagnosticItem {
  area: string;
  status: 'ok' | 'warning' | 'error';
  title: TextRef;
  detail: TextRef | null;
  solution: TextRef | null;
}

export interface StorageOverview {
  instances: { id: string; name: string; worlds: number; mods: number; rest: number }[];
  backups: number;
  game: number;
  java: number;
  cache: number;
  logs: number;
  servers: number;
  total: number;
  gameLogs: number;
  inactive: InactiveInstance[] | null;
}

export interface InactiveInstance {
  id: string;
  name: string;
  size: number;
  lastPlayed: string | null;
  createdAt: string;
}

export interface PlaytimeOverview {
  totalSeconds: number;
  last7DaysSeconds: number;
  last30DaysSeconds: number;
  activeDays: number;
  currentStreak: number;
  longestStreak: number;
  firstPlayed: string | null;
  days: Record<string, number>;
  weekdays: number[];
  instances: { id: string; name: string; totalSeconds: number; last30DaysSeconds: number; yearSeconds: number; lastPlayed: string | null }[];
  places: { kind: 'world' | 'server'; id: string; name: string; instanceId: string; instanceName: string; seconds: number; lastPlayed: string | null }[];
  year: {
    year: number;
    seconds: number;
    activeDays: number;
    topInstanceId: string | null;
    topInstanceName: string | null;
    topInstanceSeconds: number;
    topMonth: number;
    topMonthSeconds: number;
    bestDay: string | null;
    bestDaySeconds: number;
  };
}

export type BundleModState = 'available' | 'installed' | 'disabled' | 'unavailable' | 'conflict';

export type ModBundleId = 'performance' | 'recommended';

export interface BundleModOption {
  key: string;
  name: string;
  group: string;
  preselected: boolean;
  state: BundleModState;
  projectId: string | null;
  versionId: string | null;
  iconUrl: string | null;
  conflict: string | null;
  file: string | null;
  excludes: string[];
}

export interface ModBundlePreview {
  bundle: ModBundleId;
  supported: boolean;
  locked: boolean;
  minecraftVersion: string;
  loader: string;
  mods: BundleModOption[];
}

export type PerformanceProfileId = 'quiet' | 'balanced' | 'max';

export interface PerformanceProfile {
  id: PerformanceProfileId;
  memoryMb: number;
  renderDistance: number;
  simulationDistance: number;
  maxFps: number;
  graphicsMode: number;
  particles: number;
  entityShadows: boolean;
  tunedJava: boolean;
}

export interface PerformanceAdvice {
  recommended: PerformanceProfileId;
  current: PerformanceProfileId | null;
  totalMemoryMb: number;
  dedicatedGraphics: boolean;
  graphicsName: string | null;
  sharedVideo: boolean;
  profiles: PerformanceProfile[];
}

export interface PerformanceSession {
  startedAt: string;
  minutes: number;
  averageFps: number;
  lowFps: number;
  modSet: string;
  modCount: number;
  memoryMb: number;
  profile: PerformanceProfileId | null;
}

export interface PerformanceData {
  advice: PerformanceAdvice;
  sessions: PerformanceSession[];
  modSets: Record<string, string[]>;
}

export interface FileRef {
  id: string;
  name: string;
  size?: number;
}

export interface InitData {
  version: string;
  shortVersion: string;
  settings: LauncherSettings;
  state: UiState;
  accounts: AccountView[];
  needsLogin: boolean;
  setupDone: boolean;
  devAuth: boolean;
  curseForge: boolean;
  unread: number;
  update: UpdateView | null;
  jobs: JobInfo[];
  running: { instanceId: string; name: string; startedAt: string; pid: number }[];
  serviceAvailable: boolean;
  totalRamMb: number;
  axoModVersions: string[];
  axoModByLoader?: Record<string, string[]>;
  presets: Record<string, AccentGradient>;
}

export interface ForeignInstanceView {
  id: string;
  name: string;
  loader: LoaderType | null;
  minecraftVersion: string | null;
  loaderVersion: string | null;
  worlds: number;
  mods: number;
  shared: boolean;
  modrinthMods: number;
  hint: TextRef | null;
  problem: TextRef | null;
}

export interface ForeignLauncherView {
  id: string;
  name: string;
  installed: boolean;
  instances: ForeignInstanceView[];
  problem: TextRef | null;
}

export interface ForeignImportParts {
  worlds: boolean;
  mods: boolean;
  packs: boolean;
  settings: boolean;
  screenshots: boolean;
}

export interface ForeignImportResult {
  name: string;
  instanceId: string | null;
  notes: TextRef[];
  error: TextRef | null;
}

export interface ServerImportDraft {
  folderRef: string;
  info: {
    name: string;
    software: ServerSoftware;
    version: string | null;
    port: number;
    maxPlayers: number;
    eulaAccepted: boolean;
    worlds: number;
    plugins: number;
    mods: number;
  };
}

export interface ProjectDetails {
  project: ContentProject;
  body: string;
  bodyIsHtml: boolean;
  gallery: { url: string; title: string | null; description: string | null }[];
  links: { kind: string; url: string; label: string | null }[];
  license: string | null;
  followers: number;
  published: string | null;
  clientSide: string | null;
  serverSide: string | null;
}

export interface ModConfigFile {
  path: string;
  format: 'toml' | 'json' | 'json5' | 'properties' | 'yaml' | 'text';
  size: number;
  modified: string;
  modName: string | null;
  iconUrl: string | null;
}

export interface ModConfigDocument {
  path: string;
  format: ModConfigFile['format'];
  text: string;
  version: string;
  modified: string;
}

export interface ModConfigBackup {
  id: string;
  at: string;
  size: number;
}

export interface ConfigSource {
  read: () => Promise<ModConfigDocument>;
  save: (text: string, version: string) => Promise<ModConfigDocument>;
  backups: () => Promise<ModConfigBackup[]>;
  restore: (backup: string) => Promise<ModConfigDocument>;
  // Fehlt bei Dateien auf einem anderen Rechner.
  reveal?: () => Promise<unknown>;
}

export interface ModConfigHit {
  path: string;
  line: number;
  text: string;
}

export interface ShaderPackInfo {
  file: string;
  active: boolean;
}

export interface ShaderOption {
  name: string;
  toggle: boolean;
  default: string;
  values: string[];
  label: string;
  comment: string | null;
  slider: boolean;
  valueLabels: Record<string, string>;
  prefix: string | null;
  suffix: string | null;
}

export interface ShaderScreen {
  id: string;
  label: string;
  comment: string | null;
  items: string[];
}

export interface ShaderProfile {
  id: string;
  label: string;
  values: Record<string, string>;
}

export interface ShaderOptionsDocument {
  file: string;
  options: ShaderOption[];
  screens: ShaderScreen[];
  profiles: ShaderProfile[];
  profileComment: string | null;
  values: Record<string, string>;
  version: string;
}
