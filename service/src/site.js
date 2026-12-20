// Öffentliche Seiten der Domain: install.axoclient.app liefert das Installationsskript für axoserver,
// axoclient.app und www führen zum Download des Launchers. Der Dienst selbst läuft unter api.axoclient.app.

const RELEASES = "https://github.com/MrLotl/AxoClient/releases/latest";

// Alles steht in main: bricht der Download mittendrin ab, führt sh nichts Halbes aus.
const SCRIPT = `#!/bin/sh
# Installiert axoserver und zeigt den Code für AxoClient.
#   curl -fsSL https://install.axoclient.app | sh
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

  url="${RELEASES}/download/axoserver-linux-$arch"
  echo '  axoserver wird heruntergeladen ...'
  if command -v curl >/dev/null 2>&1; then
    curl -fsSL -o "$part" "$url" || fail 'Der Download hat nicht geklappt. Versuche es später noch einmal.'
  elif command -v wget >/dev/null 2>&1; then
    wget -qO "$part" "$url" || fail 'Der Download hat nicht geklappt. Versuche es später noch einmal.'
  else
    fail 'Zum Herunterladen fehlt curl oder wget.'
  fi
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
  if (hostname === "install.axoclient.app" || (pathname === "/install" && read)) {
    return read && (pathname === "/" || pathname === "/install")
      ? new Response(SCRIPT, { headers: { "Content-Type": "text/plain; charset=utf-8", "Cache-Control": "public, max-age=300", "X-Content-Type-Options": "nosniff" } })
      : new Response("Nicht gefunden\n", { status: 404 });
  }
  return hostname === "axoclient.app" || hostname === "www.axoclient.app" ? Response.redirect(RELEASES, 302) : null;
}
