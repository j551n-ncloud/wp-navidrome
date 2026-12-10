#!/bin/sh
# Build the app and install it on the phone.
#
# Mac mode: build on this machine, install on the phone that is connected
# to this machine by USB. Needs tools/macbuild/sdk and wpdeploy (see README).
#
#   ./deploy.sh mac [Debug|Release] [nodeploy]
#
# Build PC mode: copy the project to the Windows build PC over SSH, build it
# there and install it on the phone that is connected to that PC by USB.
#
#   WP_BUILD_HOST=user@windows-pc ./deploy.sh [Debug|Release] [nodeploy|install]
#
# The default updates the installed app and keeps its data. Use "install"
# only for the first installation: it deletes the app data on the phone.
#
# WP_BUILD_DIR sets the folder on the PC (default C:\build\wp-navidrome).
# WPDEPLOY_DIR sets the wpdeploy folder (default: wpdeploy next to this repository).
# The Mac build precompiles the XAP with Wine (see tools/macbuild/precompile.py).
# WP_MDIL_HOST (Mac mode) does that step on a Windows build PC instead.
set -eu

if [ "${1:-}" = mac ]; then
  cd "$(dirname "$0")"
  conf=${2:-Debug}
  python3 tools/macbuild/build.py "$conf"
  xap=src/WpNavidrome/Bin/$conf/WpNavidrome_${conf}_AnyCPU_deploy.xap
  # Precompile to MDIL, or every page loads slowly on the phone. Wine on this
  # Mac by default, a Windows PC when WP_MDIL_HOST is set.
  if [ -n "${WP_MDIL_HOST:-}" ]; then
    if out=$(python3 tools/macbuild/precompile.py "$xap" "$WP_MDIL_HOST"); then
      xap=$out
      echo "Precompiled $xap on $WP_MDIL_HOST"
    else
      echo "Precompile failed, installing without MDIL (slow pages)" >&2
    fi
  elif [ -d tools/macbuild/mdil ]; then
    if out=$(python3 tools/macbuild/precompile.py "$xap"); then
      xap=$out
      echo "Precompiled $xap"
    else
      echo "Precompile failed, installing without MDIL (slow pages)" >&2
    fi
  fi
  [ "${3:-}" = nodeploy ] && exit 0
  wpdeploy=${WPDEPLOY_DIR:-$(cd .. && pwd)/wpdeploy}
  python=$wpdeploy/.venv/bin/python
  [ -x "$python" ] || python=python3
  # Always "update": "install" would delete the app data on the phone.
  exec "$python" "$wpdeploy/wpdeploy.py" update "$xap"
fi

host=${WP_BUILD_HOST:?set WP_BUILD_HOST, for example user@windows-pc}
dir=${WP_BUILD_DIR:-'C:\build\wp-navidrome'}
conf=${1:-Debug}
mode=${2:-}

cd "$(dirname "$0")"

# The PC's OpenSSH server runs cmd.exe, so the remote commands are cmd syntax.
ssh "$host" "if not exist \"$dir\" mkdir \"$dir\""
tar -czf - --exclude .git --exclude Bin --exclude obj --exclude .vs . \
  | ssh "$host" "tar -xzf - -C \"$dir\""
ssh "$host" "cd /d \"$dir\" && build.cmd $conf $mode"
