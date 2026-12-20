import { has, t } from '../i18n';
import type { ConfigCategory, ConfigEntry, ConfigModel } from './modConfig';

type Rule = { options?: string[]; min?: number; max?: number };

// Kategorien der Smart-Ansicht, innerhalb nach Wichtigkeit sortiert.
const CATEGORIES: { id: string; icon: string; shortcut?: boolean; keys: string[] }[] = [
  { id: 'important', icon: 'star', shortcut: true, keys: ['motd', 'max-players', 'gamemode', 'difficulty', 'pvp', 'white-list', 'online-mode', 'view-distance'] },
  { id: 'players', icon: 'lock', keys: ['max-players', 'online-mode', 'white-list', 'enforce-whitelist', 'player-idle-timeout', 'hide-online-players', 'enforce-secure-profile', 'prevent-proxy-connections', 'text-filtering-config', 'log-ips'] },
  { id: 'world', icon: 'world', keys: ['level-seed', 'level-name', 'level-type', 'generate-structures', 'allow-nether', 'spawn-monsters', 'spawn-animals', 'spawn-npcs', 'max-world-size', 'generator-settings', 'initial-enabled-packs', 'initial-disabled-packs'] },
  { id: 'rules', icon: 'flag', keys: ['gamemode', 'force-gamemode', 'difficulty', 'hardcore', 'pvp', 'allow-flight', 'spawn-protection'] },
  { id: 'commands', icon: 'shield', keys: ['enable-command-block', 'op-permission-level', 'function-permission-level', 'broadcast-console-to-ops'] },
  { id: 'performance', icon: 'bolt', keys: ['view-distance', 'simulation-distance', 'entity-broadcast-range-percentage', 'pause-when-empty-seconds', 'max-tick-time', 'sync-chunk-writes', 'region-file-compression', 'max-chained-neighbor-updates'] },
  { id: 'network', icon: 'globe', keys: ['motd', 'server-port', 'server-ip', 'enable-status', 'accepts-transfers', 'network-compression-threshold', 'rate-limit', 'use-native-transport', 'bug-report-link'] },
  { id: 'pack', icon: 'image', keys: ['resource-pack', 'require-resource-pack', 'resource-pack-prompt', 'resource-pack-sha1', 'resource-pack-id'] },
  { id: 'remote', icon: 'terminal', keys: ['enable-rcon', 'rcon.port', 'rcon.password', 'broadcast-rcon-to-ops', 'enable-query', 'query.port', 'enable-jmx-monitoring'] }
];

const RULES: Record<string, Rule> = {
  gamemode: { options: ['survival', 'creative', 'adventure', 'spectator'] },
  difficulty: { options: ['peaceful', 'easy', 'normal', 'hard'] },
  'server-port': { min: 1024, max: 65535 },
  'query.port': { min: 1, max: 65535 },
  'rcon.port': { min: 1, max: 65535 },
  'max-players': { min: 1, max: 500 },
  'view-distance': { min: 2, max: 32 },
  'simulation-distance': { min: 2, max: 32 },
  'spawn-protection': { min: 0 },
  'op-permission-level': { min: 0, max: 4 },
  'function-permission-level': { min: 1, max: 4 },
  'entity-broadcast-range-percentage': { min: 10, max: 1000 }
};

// Diese Werte bleiben Text, auch wenn gerade nur eine Zahl darin steht, etwa beim Tippen einer IP-Adresse.
const TEXT = ['motd', 'server-ip', 'level-seed', 'level-name', 'level-type', 'generator-settings', 'initial-enabled-packs', 'initial-disabled-packs', 'region-file-compression',
  'resource-pack', 'resource-pack-sha1', 'resource-pack-id', 'resource-pack-prompt', 'rcon.password', 'bug-report-link', 'text-filtering-config'];

export function decodeProperty(value: string): string {
  return value.replace(/\\(?:u([0-9a-fA-F]{4})|(.))/g, (_, hex?: string, char?: string) =>
    hex ? String.fromCharCode(parseInt(hex, 16)) : char === 'n' ? '\n' : char === 't' ? '\t' : char === 'r' ? '\r' : (char ?? '')
  );
}

export function encodeProperty(_entry: ConfigEntry, value: string): string {
  return value.replace(/\\/g, '\\\\').replace(/\n/g, '\\n').replace(/\r/g, '\\r').replace(/\t/g, '\\t').replace(/^ /, '\\ ');
}

// Gibt den rohen Zeilen der server.properties verständliche Namen und ordnet sie in Kategorien ein. Unbekannte Schlüssel stehen unter "Weitere".
export function adaptProperties(model: ConfigModel): ConfigModel {
  const text = (part: string, key: string) => (has(`localServers.properties.${part}.${key}`) ? t(`localServers.properties.${part}.${key}`) : undefined);
  const entries = model.entries.map((entry): ConfigEntry => {
      const rule = RULES[entry.key] ?? {};
      const value = decodeProperty(entry.value);
      const choice = rule.options?.includes(value);
      return {
        ...entry,
        label: text('keys', entry.key),
        comment: text('hints', entry.key) ?? '',
        value,
        kind: choice ? 'enum' : TEXT.includes(entry.key) ? 'string' : rule.min !== undefined ? 'number' : entry.kind,
        integer: rule.min !== undefined || entry.integer,
        options: choice ? rule.options : undefined,
        optionLabels: choice ? Object.fromEntries(rule.options!.map((o) => [o, t(`localServers.properties.values.${o}`)])) : undefined,
        min: rule.min,
        max: rule.max
      };
    });
  const present = new Set(entries.map((e) => e.key));
  const known = new Set(CATEGORIES.flatMap((c) => c.keys));
  const categories: ConfigCategory[] = [...CATEGORIES, { id: 'other', icon: 'more', keys: [...present].filter((key) => !known.has(key)) }]
    .map((c) => ({ ...c, label: t(`localServers.properties.groups.${c.id}`), hint: t(`localServers.properties.groups.${c.id}Hint`), keys: c.keys.filter((key) => present.has(key)) }))
    .filter((c) => c.keys.length > 0);
  return { ...model, entries, categories };
}
