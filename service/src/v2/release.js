// Launcher veröffentlichen per Knopfdruck (nur Besitzer, mit Zwei-Faktor). Der Dienst startet auf GitHub den Workflow
// "Release" (.github/workflows/release.yml) und kann eine Beta ohne Neubau zur stabilen Version machen.
//
// Einrichtung einmalig: Fine-grained Token auf GitHub für dieses Repository mit "Actions: Read and write" und
// "Contents: Read and write" anlegen und als Secret hinterlegen: npx wrangler secret put GITHUB_TOKEN
// Repository und Branch stehen in wrangler.toml (GITHUB_REPO, RELEASE_BRANCH).

import { json, need } from "../http.js";
import { adminLog } from "../shared.js";

const VERSION = /^(\d{1,4})\.(\d{1,4})\.(\d{1,4})$/;
const WORKFLOW = "release.yml";

function settingsOf(env) {
  const repo = typeof env.GITHUB_REPO === "string" && /^[\w.-]+\/[\w.-]+$/.test(env.GITHUB_REPO) ? env.GITHUB_REPO : null;
  return { repo, branch: env.RELEASE_BRANCH || "dev", token: env.GITHUB_TOKEN || null };
}

async function github(env, method, path, body) {
  const { repo, token } = settingsOf(env);
  need(repo && token, 503, "release_unavailable", "Auf dem Dienst fehlen GITHUB_TOKEN oder GITHUB_REPO.");
  const response = await fetch(`https://api.github.com/repos/${repo}${path}`, {
    method,
    headers: {
      Authorization: `Bearer ${token}`,
      Accept: "application/vnd.github+json",
      "X-GitHub-Api-Version": "2022-11-28",
      "User-Agent": "axoclient-service"
    },
    body: body ? JSON.stringify(body) : undefined
  });
  if (response.status === 401 || response.status === 403)
    need(false, 502, "release_forbidden", "GitHub lehnt das Token ab (Rechte: Actions und Contents, Lesen und Schreiben).");
  need(response.ok, 502, "release_failed", `GitHub antwortet mit ${response.status}.`);
  return response.status === 204 ? null : response.json();
}

export function parseVersion(text) {
  const match = VERSION.exec(String(text ?? "").replace(/^v/, ""));
  return match ? match.slice(1, 4).map(Number) : null;
}

const compare = (a, b) => a[0] - b[0] || a[1] - b[1] || a[2] - b[2];
const format = version => version.join(".");

/** Nächste Versionen nach der höchsten veröffentlichten (egal ob stabil oder Beta). */
export function suggestions(versions) {
  const highest = versions.reduce((best, version) => (!best || compare(version, best) > 0 ? version : best), null) ?? [0, 0, 0];
  return {
    patch: format([highest[0], highest[1], highest[2] + 1]),
    minor: format([highest[0], highest[1] + 1, 0]),
    major: format([highest[0] + 1, 0, 0])
  };
}

async function releases(env) {
  const list = await github(env, "GET", "/releases?per_page=30");
  // GitHubs Liste führt neue Releases manchmal erst verzögert: die neuesten Tags direkt nachsehen
  const known = new Set(list.map(release => release.tag_name));
  const newestListed = list.map(release => parseVersion(release.tag_name)).filter(Boolean)
    .reduce((best, version) => (!best || compare(version, best) > 0 ? version : best), null);
  const tags = await github(env, "GET", "/tags?per_page=10").catch(() => []);
  for (const tag of tags.filter(tag => !known.has(tag.name) && parseVersion(tag.name)
    && (!newestListed || compare(parseVersion(tag.name), newestListed) > 0)).slice(0, 3)) {
    const release = await github(env, "GET", `/releases/tags/${encodeURIComponent(tag.name)}`).catch(() => null);
    if (release)
      list.push(release);
  }
  return list.filter(release => !release.draft && parseVersion(release.tag_name))
    .map(release => ({
      id: release.id, version: format(parseVersion(release.tag_name)), beta: release.prerelease, created: Date.parse(release.created_at),
      url: release.html_url
    }));
}

/** GET /v2/admin/release: Stand der Veröffentlichungen, Vorschläge für die nächste Version, letzte Läufe. */
export async function v2ReleaseState({ env }) {
  const { repo, branch, token } = settingsOf(env);
  if (!repo || !token)
    return json({ configured: false, repo, branch });
  const [list, runs] = await Promise.all([
    releases(env),
    github(env, "GET", `/actions/workflows/${WORKFLOW}/runs?per_page=5`)
  ]);
  const stable = list.filter(release => !release.beta).sort((a, b) => compare(parseVersion(b.version), parseVersion(a.version)))[0] ?? null;
  const beta = list.filter(release => release.beta).sort((a, b) => compare(parseVersion(b.version), parseVersion(a.version)))[0] ?? null;
  return json({
    configured: true, repo, branch, stable, beta,
    // Eine Beta, die neuer ist als die stabile Version, lässt sich ohne Neubau übernehmen
    promotable: beta && (!stable || compare(parseVersion(beta.version), parseVersion(stable.version)) > 0) ? beta : null,
    next: suggestions(list.map(release => parseVersion(release.version))),
    runs: (runs?.workflow_runs ?? []).map(run => ({
      id: run.id, title: run.display_title, status: run.status, conclusion: run.conclusion, created: Date.parse(run.created_at),
      url: run.html_url
    }))
  });
}

/** POST /v2/admin/release { version, channel }: Workflow "Release" starten (baut, prüft, veröffentlicht). */
export async function v2ReleasePublish({ env, db, me, body }) {
  const version = parseVersion(body.version);
  need(version, 400, "invalid_version", "Die Version braucht drei Teile, z. B. 2.1.1.");
  need(body.channel === "stable" || body.channel === "beta", 400, "invalid_request");
  const existing = (await releases(env)).map(release => parseVersion(release.version));
  need(existing.every(other => compare(version, other) > 0), 409, "version_exists", "Diese Version ist nicht höher als die letzte.");
  const { branch } = settingsOf(env);
  await github(env, "POST", `/actions/workflows/${WORKFLOW}/dispatches`, {
    ref: branch, inputs: { version: format(version), channel: body.channel }
  });
  await adminLog(db, me, "release", null, `${format(version)} (${body.channel})`).run();
  return json({ ok: true });
}

/** POST /v2/admin/release/promote { version }: eine Beta zur stabilen Version machen (dieselbe Datei, kein Neubau). */
export async function v2ReleasePromote({ env, db, me, body }) {
  const version = parseVersion(body.version);
  need(version, 400, "invalid_version");
  const release = (await releases(env)).find(entry => entry.version === format(version));
  need(release?.beta, 404, "not_found", "Diese Beta gibt es nicht (mehr).");
  await github(env, "PATCH", `/releases/${release.id}`, { prerelease: false, make_latest: "true" });
  await adminLog(db, me, "release.promote", null, format(version)).run();
  return json({ ok: true });
}
