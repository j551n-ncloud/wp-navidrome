#!/bin/sh
# One-time setup for the local MDIL precompile (Wine on the Mac).
#
#   tools/macbuild/setup-mdil.sh [windows-pc]
#
# Installs Wine with wine-mono under ~/Applications and ~/.wine-mdil. With a
# windows-pc argument it also copies the MDIL tools from that PC over SSH,
# otherwise copy "MdilXapCompilev8.0" from
# C:\Program Files (x86)\Microsoft SDKs\Windows Phone\v8.1\Tools\AppDeploy\
# to tools/macbuild/mdil/ by hand.
set -eu

WINE_VERSION=11.23
MONO_VERSION=11.3.0
APP="$HOME/Applications/Wine Stable.app"
PREFIX="${WINEPREFIX:-$HOME/.wine-mdil}"
TOOL="$(cd "$(dirname "$0")" && pwd)/mdil"

if ! /usr/bin/arch -x86_64 /usr/bin/true 2>/dev/null; then
  echo "Installing Rosetta 2"
  softwareupdate --install-rosetta --agree-to-license
fi

if [ ! -x "$APP/Contents/Resources/wine/bin/wine" ]; then
  echo "Installing Wine $WINE_VERSION"
  tmp=$(mktemp -d)
  curl -fL -o "$tmp/wine.tar.xz" \
    "https://github.com/Gcenx/macOS_Wine_builds/releases/download/$WINE_VERSION/wine-devel-$WINE_VERSION-macos-x64.tar.xz"
  tar -xJf "$tmp/wine.tar.xz" -C "$tmp"
  mkdir -p "$APP"
  cp -R "$tmp/wine/Contents" "$APP/"
  rm -rf "$tmp"
fi

W="$APP/Contents/Resources/wine/bin/wine"
export WINEPREFIX="$PREFIX" WINEDEBUG=-all MVK_CONFIG_LOG_LEVEL=0

if [ ! -d "$PREFIX/drive_c/windows/mono" ]; then
  echo "Installing wine-mono $MONO_VERSION"
  tmp=$(mktemp -d)
  curl -fL -o "$tmp/wine-mono.msi" \
    "https://dl.winehq.org/wine/wine-mono/$MONO_VERSION/wine-mono-$MONO_VERSION-x86.msi"
  "$W" msiexec /i "$tmp/wine-mono.msi" /q
  rm -rf "$tmp"
fi

if [ -n "${1:-}" ] && [ ! -d "$TOOL" ]; then
  echo "Copying the MDIL tools from $1"
  mkdir -p "$TOOL"
  ssh "$1" "tar -cf - -C \"C:\\Program Files (x86)\\Microsoft SDKs\\Windows Phone\\v8.1\\Tools\\AppDeploy\\MdilXapCompilev8.0\" ." \
    | tar -xf - -C "$TOOL"
fi

[ -d "$TOOL" ] || { echo "MDIL tools missing in $TOOL, copy them from the Windows PC" >&2; exit 1; }
"$W" --version
echo "Ready: ./deploy.sh mac Release"
