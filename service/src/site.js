// Öffentliche Seiten der Domain: install-server.axoclient.app liefert das Installationsskript für axoserver,
// axoclient.app und www führen zum Download des Launchers. Der Dienst selbst läuft unter api.axoclient.app.

const RELEASES = "https://github.com/MrLotl/AxoClient/releases/latest";
// Die zweite Adresse steht noch in der Beta 3.0.0.
const SCRIPT_HOSTS = ["install-server.axoclient.app", "install.axoclient.app"];
const API = "https://api.github.com/repos/MrLotl/AxoClient/releases?per_page=30";

// Alles steht in main: bricht der Download mittendrin ab, führt sh nichts Halbes aus.
const SCRIPT = String.raw`#!/bin/sh
# Installiert axoserver und zeigt den Code für AxoClient.
#   curl -fsSL https://install-server.axoclient.app | sh
main() {
  set -eu

  fail() {
    printf '\n  %s\n\n' "$1" >&2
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
  pid=
  cleanup() {
    if [ -n "$pid" ]; then
      kill "$pid" 2>/dev/null || true
      wait "$pid" 2>/dev/null || true
    fi
    rm -f "$part"
    [ "$colors" = 0 ] || printf '\033[0m\033[?25h' >&2
  }

  # Farben für den Balken. Über SSH und sudo ist COLORTERM meist nicht gesetzt, dann gibt es den Verlauf in 256 Farben.
  colors=0
  truecolor="$(printenv COLORTERM || true)"
  term="$(printenv TERM || true)"
  if [ -t 2 ]; then
    case "$truecolor:$term" in
      truecolor:*|24bit:*) colors=full ;;
      *:*256color*) colors=256 ;;
    esac
  fi
  trap cleanup EXIT
  trap 'exit 1' HUP INT TERM

  if command -v curl >/dev/null 2>&1; then
    headers() { curl -fsIL "$1" 2>/dev/null; }
    read_url() { curl -fsSL "$1" 2>/dev/null; }
    save() { exec curl -fsSL -o "$2" "$1"; }
  elif command -v wget >/dev/null 2>&1; then
    headers() { wget -S --spider "$1" 2>&1; }
    read_url() { wget -qO- "$1" 2>/dev/null; }
    save() { exec wget -qO "$2" "$1"; }
  else
    fail 'Zum Herunterladen fehlt curl oder wget.'
  fi

  file="axoserver-linux-$arch"
  url="${RELEASES}/download/$file"
  # Liegt es in der neuesten Version nicht, tut es die neueste Beta.
  if ! info="$(headers "$url")"; then
    url="$(read_url '${API}' | grep -o "https://github.com/[^ ]*/$file" | head -n 1 || true)"
    [ -n "$url" ] && info="$(headers "$url")" || fail 'axoserver ist gerade nicht erreichbar. Versuche es später noch einmal.'
  fi
  # Nach den Weiterleitungen zählt die letzte Angabe.
  size="$(printf '%s\n' "$info" | tr -d '\r' | sed -n 's/^ *[Cc]ontent-[Ll]ength: *\([0-9][0-9]*\).*/\1/p' | tail -n 1)"

  esc="$(printf '\033')"
  bar() {
    percent=$(($1 * 100 / size))
    [ "$percent" -le 100 ] || percent=100
    filled=$((percent * 30 / 100))
    line=
    i=0
    while [ "$i" -lt 30 ]; do
      if [ "$colors" = 0 ]; then
        if [ "$i" -lt "$filled" ]; then line="$line#"; else line="$line."; fi
      elif [ "$i" -ge "$filled" ]; then
        line="$line$esc[48;5;238m "
      elif [ "$colors" = full ]; then
        line="$line$esc[48;2;$((244 - i * 120 / 29));$((63 - i * 5 / 29));$((148 + i * 89 / 29))m "
      else
        case $((i / 5)) in 0) c=205 ;; 1) c=169 ;; 2) c=170 ;; 3) c=134 ;; 4) c=98 ;; *) c=99 ;; esac
        line="$line$esc[48;5;$c""m "
      fi
      i=$((i + 1))
    done
    [ "$colors" = 0 ] || line="$line$esc[0m"
    printf '\r  %s %3d %%' "$line" "$percent" >&2
  }

  echo '  axoserver wird heruntergeladen'
  # save ersetzt sich durch curl oder wget, so beendet ein Abbruch auch den Download.
  save "$url" "$part" &
  pid=$!
  # Den Balken gibt es nur, wenn jemand zusieht.
  if [ -t 2 ] && [ -n "$size" ]; then
    [ "$colors" = 0 ] || printf '\033[?25l' >&2
    while kill -0 "$pid" 2>/dev/null; do
      if [ -f "$part" ]; then bar "$(wc -c < "$part")"; else bar 0; fi
      sleep 0.1 2>/dev/null || sleep 1
    done
  fi
  if wait "$pid"; then ok=1; else ok=0; fi
  pid=
  if [ -t 2 ] && [ -n "$size" ]; then
    [ "$ok" = 0 ] || bar "$size"
    echo >&2
    [ "$colors" = 0 ] || printf '\033[?25h' >&2
  fi
  [ "$ok" = 1 ] || fail 'Der Download hat nicht geklappt. Versuche es später noch einmal.'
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
