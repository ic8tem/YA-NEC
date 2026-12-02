#!/usr/bin/env bash
# YA-NEC - file per Flathub (repository flathub/io.github.ic8tem.YA-NEC), come per IP-DESK-CTRL:
#   io.github.ic8tem.YA-NEC.yml   manifest: compila dai sorgenti (tag v<versione>) con il .NET 8 dell'SDK di Flathub
#   nuget-sources.json             pacchetti NuGet scaricati prima (sui server di Flathub non c'e' rete)
#   ya-nec.sh, .desktop, .metainfo.xml
# Uso: packaging/flathub/make-flathub.sh <versione> <commit del tag> <cartella dei sorgenti del tag> <cartella di uscita>
set -euo pipefail
VERSION="$1"; COMMIT="$2"; SRC="$(cd "$3" && pwd)"; mkdir -p "$4"; OUT="$(cd "$4" && pwd)"
QUI="$(cd "$(dirname "$0")" && pwd)"
ID=io.github.ic8tem.YA-NEC

# pacchetti NuGet: una pubblicazione di prova con il .NET dell'SDK di Flathub, per x86_64 e aarch64
flatpak remote-add --user --if-not-exists flathub https://dl.flathub.org/repo/flathub.flatpakrepo
flatpak install --user -y --noninteractive flathub org.freedesktop.Sdk//24.08 org.freedesktop.Sdk.Extension.dotnet8//24.08 >/dev/null
PKGS="$(mktemp -d)"
for rid in linux-x64 linux-arm64; do
  flatpak run --env=DOTNET_CLI_TELEMETRY_OPTOUT=true --env=DOTNET_NOLOGO=true --command=sh \
    --runtime=org.freedesktop.Sdk//24.08 --share=network --filesystem=host --filesystem="$PKGS" \
    org.freedesktop.Sdk.Extension.dotnet8//24.08 -c \
    'PATH="$PATH:/usr/lib/sdk/dotnet8/bin" LD_LIBRARY_PATH="${LD_LIBRARY_PATH:-}:/usr/lib/sdk/dotnet8/lib" exec dotnet publish "$@"' \
    -- "$SRC/YA-NEC.csproj" -c Release -r "$rid" --self-contained true --packages "$PKGS" -o "$PKGS/.prova-$rid"
done
python3 - "$PKGS" "$OUT/nuget-sources.json" <<'PY'
import base64, glob, json, os, sys
pk, out = sys.argv[1], sys.argv[2]
src = []
for f in sorted(glob.glob(os.path.join(pk, "*", "*", "*.nupkg.sha512"))):
    ver = os.path.basename(os.path.dirname(f)); name = os.path.basename(os.path.dirname(os.path.dirname(f)))
    sha = base64.b64decode(open(f).read().strip()).hex()
    src.append({"type": "file", "url": f"https://api.nuget.org/v3-flatcontainer/{name}/{ver}/{name}.{ver}.nupkg",
                "sha512": sha, "dest": "nuget-sources", "dest-filename": f"{name}.{ver}.nupkg"})
json.dump(src, open(out, "w"), indent=4)
print(len(src), "pacchetti NuGet")
PY

cat > "$OUT/$ID.yml" <<YAML
id: $ID
runtime: org.freedesktop.Platform
runtime-version: '24.08'
sdk: org.freedesktop.Sdk
sdk-extensions:
  - org.freedesktop.Sdk.Extension.dotnet8
command: ya-nec
finish-args:
  - --share=ipc
  - --socket=x11
  - --device=dri
  # update check, maps and data downloads from the menus
  - --share=network
  # .nec/.maa models, PDFs and images chosen by the user
  - --filesystem=home
  - --env=DOTNET_CLI_TELEMETRY_OPTOUT=1
build-options:
  append-path: /usr/lib/sdk/dotnet8/bin
  append-ld-library-path: /usr/lib/sdk/dotnet8/lib
  env:
    DOTNET_CLI_TELEMETRY_OPTOUT: 'true'
    DOTNET_NOLOGO: 'true'
  arch:
    x86_64:
      env:
        RUNTIME: linux-x64
    aarch64:
      env:
        RUNTIME: linux-arm64
modules:
  - name: ya-nec
    buildsystem: simple
    sources:
      - type: git
        url: https://github.com/ic8tem/YA-NEC.git
        tag: v$VERSION
        commit: $COMMIT
      - nuget-sources.json
      - type: file
        path: ya-nec.sh
      - type: file
        path: $ID.desktop
      - type: file
        path: $ID.metainfo.xml
    build-commands:
      - dotnet publish YA-NEC.csproj -c Release -r \$RUNTIME --self-contained true --source ./nuget-sources -p:Version=$VERSION -o /app/lib/ya-nec
      # aggiornamenti da Flathub: l'aggiornamento automatico interno resta spento
      - touch /app/lib/ya-nec/installato-da-pacchetto
      - echo $VERSION > /app/lib/ya-nec/VERSIONE-FLATPAK
      - install -Dm755 ya-nec.sh /app/bin/ya-nec
      - install -Dm644 assets/ya-nec-256.png /app/share/icons/hicolor/256x256/apps/$ID.png
      - install -Dm644 assets/ya-nec-512.png /app/share/icons/hicolor/512x512/apps/$ID.png
      - install -Dm644 $ID.desktop /app/share/applications/$ID.desktop
      - install -Dm644 $ID.metainfo.xml /app/share/metainfo/$ID.metainfo.xml
YAML
cp "$QUI/ya-nec.sh" "$QUI/$ID.desktop" "$OUT/"
sed -e "s/@VERSIONE@/$VERSION/g" -e "s/@DATA@/$(date -u +%Y-%m-%d)/g" "$QUI/$ID.metainfo.xml" > "$OUT/$ID.metainfo.xml"
ls -la "$OUT"
