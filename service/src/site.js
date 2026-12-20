// Öffentliche Seiten der Domain: install-server.axoclient.app liefert das Installationsskript für axoserver,
// axoclient.app und www führen zum Download des Launchers. Der Dienst selbst läuft unter api.axoclient.app.

const RELEASES = "https://github.com/MrLotl/AxoClient/releases/latest";
// Die zweite Adresse steht noch in der Beta 3.0.0.
const SCRIPT_HOSTS = ["install-server.axoclient.app", "install.axoclient.app"];
const API = "https://api.github.com/repos/MrLotl/AxoClient/releases?per_page=30";

// Alles steht in main: bricht der Download mittendrin ab, führt sh nichts Halbes aus.
const SCRIPT = `#!/bin/sh
# Installiert axoserver und zeigt den Code für AxoClient.
#   curl -fsSL https://install-server.axoclient.app | sh
main() {
  set -eu

  fail() {
    printf '\\n  %s\\n\\n' "$1" >&2
    exit 1
  }

  [ "$(uname -s)" = Linux ] || fail 'axoserver gibt es nur für Linux.'
  case "$(uname -m)" in
    x86_64|amd64) arch=x86_64 ;;
    aarch64|arm64) arch=aarch64 ;;
    *) fail "Für diesen Prozessor gibt es axoserver nicht: $(uname -m)" ;;
  esac
  if [ -f /etc/alpine-release ]; then
    fail 'Auf Alpine läuft axoserver nicht. Nimm zum Beispiel Debian oder Ubuntu.'
  fi

  if [ "$(id -u)" = 0 ]; then
    folder=/usr/local/bin
  else
    folder="$HOME/.local/bin"
  fi
  mkdir -p "$folder"
  target="$folder/axoserver"
  part="$target.part"
  trap 'rm -f "$part"' EXIT
  trap 'exit 1' HUP INT TERM

  # Den Balken gibt es nur, wenn jemand zusieht.
  if command -v curl >/dev/null 2>&1; then
    exists() { curl -fsIL -o /dev/null "$1" 2>/dev/null; }
    read_url() { curl -fsSL "$1" 2>/dev/null; }
    if [ -t 2 ]; then bar=--progress-bar; else bar=-sS; fi
    save() { curl -fL "$bar" -o "$2" "$1"; }
  elif command -v wget >/dev/null 2>&1; then
    exists() { wget -q --spider "$1" 2>/dev/null; }
    read_url() { wget -qO- "$1" 2>/dev/null; }
    if [ -t 2 ] && wget --help 2>&1 | grep -q -- --show-progress; then bar=--show-progress; else bar=-q; fi
    save() { wget -q "$bar" -O "$2" "$1"; }
  else
    fail 'Zum Herunterladen fehlt curl oder wget.'
  fi

  file="axoserver-linux-$arch"
  url="${RELEASES}/download/$file"
  # Liegt es in der neuesten Version nicht, tut es die neueste Beta.
  if ! exists "$url"; then
    url="$(read_url '${API}' | grep -o "https://github.com/[^ ]*/$file" | head -n 1 || true)"
    [ -n "$url" ] || fail 'axoserver ist gerade nicht erreichbar. Versuche es später noch einmal.'
  fi
  echo '  axoserver wird heruntergeladen ...'
  save "$url" "$part" || fail 'Der Download hat nicht geklappt. Versuche es später noch einmal.'
  chmod +x "$part"
  mv -f "$part" "$target"
  trap - EXIT HUP INT TERM

  echo "  Installiert unter $target"
  exec "$target"
}

main
`;

/** Antwort für eine öffentliche Seite oder null, wenn die Anfrage für den Dienst ist. */
export function publicPage(request) {
  const { hostname, pathname } = new URL(request.url);
  const read = request.method === "GET" || request.method === "HEAD";
  if (SCRIPT_HOSTS.includes(hostname) || (pathname === "/install" && read)) {
    return read && (pathname === "/" || pathname === "/install")
      ? new Response(SCRIPT, { headers: { "Content-Type": "text/plain; charset=utf-8", "Cache-Control": "public, max-age=300", "X-Content-Type-Options": "nosniff" } })
      : new Response("Nicht gefunden\n", { status: 404 });
  }
  return hostname === "axoclient.app" || hostname === "www.axoclient.app" ? Response.redirect(RELEASES, 302) : null;
}
