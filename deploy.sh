#!/bin/sh
# Copy the project to the Windows build PC over SSH, build it there and
# install it on the phone that is connected to that PC by USB.
#
#   WP_BUILD_HOST=user@windows-pc ./deploy.sh [Debug|Release] [nodeploy|install]
#
# The default updates the installed app and keeps its data. Use "install"
# only for the first installation: it deletes the app data on the phone.
#
# WP_BUILD_DIR sets the folder on the PC (default C:\build\wp-navidrome).
set -eu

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
