#!/bin/sh
# YA-NEC nel Flatpak: /app e' in sola lettura e il programma scrive data/ accanto all'eseguibile, quindi gira da una copia
# in $XDG_DATA_HOME/ya-nec (~/.var/app/io.github.ic8tem.YA-NEC/data/ya-nec), rinnovata a ogni nuova versione:
# si conservano data/config.ini e data/modelli.
D="${XDG_DATA_HOME:-$HOME/.local/share}/ya-nec"
V="$(cat /app/lib/ya-nec/VERSIONE-FLATPAK)"
if [ ! -f "$D/.versione-flatpak" ] || [ "$(cat "$D/.versione-flatpak")" != "$V" ]; then
  T="$(mktemp -d)"
  [ -f "$D/data/config.ini" ] && cp -a "$D/data/config.ini" "$T/"
  [ -d "$D/data/modelli" ] && cp -a "$D/data/modelli" "$T/"
  mkdir -p "$D" && cp -a /app/lib/ya-nec/. "$D/"
  [ -f "$T/config.ini" ] && cp -a "$T/config.ini" "$D/data/"
  [ -d "$T/modelli" ] && mkdir -p "$D/data/modelli" && cp -a "$T/modelli/." "$D/data/modelli/"
  rm -rf "$T"; echo "$V" > "$D/.versione-flatpak"
fi
exec "$D/YA-NEC" "$@"
