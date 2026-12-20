// Dieselben Regeln prüft der Dienst (service/src/constants.js, SERVER_NAME).
export function serverNameProblem(name: string): string | null {
  if (name.length < 3 || name.length > 24) {
    return 'serverNames.length';
  }
  return /^[a-z0-9][a-z0-9-]*[a-z0-9]$/.test(name) && !name.includes('--') ? null : 'serverNames.characters';
}

export function suggestServerName(title: string): string {
  return title
    .toLowerCase()
    .replace(/ä/g, 'ae')
    .replace(/ö/g, 'oe')
    .replace(/ü/g, 'ue')
    .replace(/ß/g, 'ss')
    .replace(/[^a-z0-9]+/g, '-')
    .slice(0, 24)
    .replace(/^-+|-+$/g, '');
}
