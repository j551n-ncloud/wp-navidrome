#!/usr/bin/env python3
"""Precompile a XAP to MDIL, so the app starts fast on the phone.

Usage: python3 tools/macbuild/precompile.py <app.xap> [ssh host]

Without a host the precompile runs locally under Wine. With a host it runs
MDILXAPCompile.exe on that Windows PC over SSH (the older way).

Prints the path of the new XAP (<app>_mdil.xap). Without MDIL, the phone
compiles every method at first use on each app start (JIT), and all pages
load slowly. AppDeployCmd does this step on its own; wpdeploy does not.

The XAP contains a MDILFileList.xml afterwards, so the phone takes the
precompiled DLLs as they are.

Local mode needs:
- Wine with wine-mono in its prefix, see setup-mdil.sh.
- The Windows Phone 8.1 MDIL tools in tools/macbuild/mdil/ (from the SDK,
  copied once from a Windows PC). They are not in git.
"""

import io
import os
import shutil
import subprocess
import sys
import tarfile
import tempfile
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
TOOL = os.path.join(ROOT, "tools", "macbuild", "mdil")
COMPILER = "MDILXAPCompile.exe"
CONFIG = "MDILXapCompileInput.xml"
REMOTE = r"C:\build\mdil"
REMOTE_COMPILER = r"C:\Program Files (x86)\Microsoft SDKs\Windows Phone\v8.1\Tools\AppDeploy\MdilXapCompilev8.0"


def wine():
    for path in (os.environ.get("WINE"),
                 shutil.which("wine"),
                 os.path.expanduser("~/Applications/Wine Stable.app/Contents/Resources/wine/bin/wine"),
                 "/Applications/Wine Stable.app/Contents/Resources/wine/bin/wine"):
        if path and os.access(path, os.X_OK):
            return path
    sys.exit("Wine not found, run tools/macbuild/setup-mdil.sh or set WINE")


def wine_env():
    env = dict(os.environ)
    env.setdefault("WINEPREFIX", os.path.expanduser("~/.wine-mdil"))
    env["WINEDEBUG"] = "-all"
    env["MVK_CONFIG_LOG_LEVEL"] = "0"  # no MoltenVK chatter on stderr
    return env


def run(cmd, **kw):
    r = subprocess.run(cmd, capture_output=True, **kw)
    if r.returncode:
        sys.stderr.write((r.stdout + r.stderr).decode("utf-8", "replace")[-3000:])
        sys.exit("Command failed: " + " ".join(cmd))
    return r.stdout.decode("utf-8", "replace")


def unpack(xap, folder):
    with zipfile.ZipFile(xap) as z:
        for name in z.namelist():
            path = os.path.join(folder, name.replace("\\", "/"))
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "wb") as f:
                f.write(z.read(name))


def repack(folder, xap):
    names = []
    with zipfile.ZipFile(xap, "w", zipfile.ZIP_DEFLATED) as z:
        for base, dirs, files in os.walk(folder):
            dirs.sort()
            for name in sorted(files):
                path = os.path.join(base, name)
                # Forward slashes inside the zip, see build.py.
                arc = os.path.relpath(path, folder).replace(os.sep, "/")
                names.append(arc)
                z.write(path, arc)
    if "MDILFileList.xml" not in names:
        sys.exit("MDILXAPCompile made no MDILFileList.xml, see the log above")


def local(xap):
    if not os.path.isdir(TOOL):
        sys.exit("MDIL tools missing in " + TOOL + ", see tools/macbuild/setup-mdil.sh")
    win = wine()
    env = wine_env()
    winepath = os.path.join(os.path.dirname(win), "winepath")
    tmp = tempfile.mkdtemp(prefix="mdil-")
    try:
        source = os.path.join(tmp, "in")
        target = os.path.join(tmp, "out")
        unpack(xap, source)
        # The copy step needs the folders: Windows makes them, Wine does not.
        shutil.copytree(source, target)
        win_in = run([winepath, "-w", source], env=env).strip()
        win_out = run([winepath, "-w", target], env=env).strip()
        win_log = run([winepath, "-w", os.path.join(tmp, "log.txt")], env=env).strip()
        r = subprocess.run([win, COMPILER, "/In:" + win_in, "/Out:" + win_out,
                            "/Config:" + CONFIG, "/Log:" + win_log],
                           cwd=TOOL, env=env, capture_output=True)
        log = r.stdout + r.stderr
        if r.returncode:
            sys.stderr.write(log.decode("utf-8", "replace")[-3000:])
            sys.exit("MDILXAPCompile failed")
        result = os.path.splitext(xap)[0] + "_mdil.xap"
        repack(target, result)
        return result
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def ssh(host, command, data=None):
    r = subprocess.run(["ssh", host, command], input=data, capture_output=True)
    if r.returncode:
        sys.stderr.write(r.stdout.decode("cp850", "replace")[-2000:] + r.stderr.decode("utf-8", "replace"))
        sys.exit("Remote command failed: " + command)
    return r.stdout


def remote(xap, host):
    # XAP entries use backslashes. Send them as a tar with real folders.
    buf = io.BytesIO()
    with zipfile.ZipFile(xap) as z, tarfile.open(fileobj=buf, mode="w") as t:
        for name in z.namelist():
            data = z.read(name)
            info = tarfile.TarInfo(name.replace("\\", "/"))
            info.size = len(data)
            t.addfile(info, io.BytesIO(data))

    ssh(host, f"(if exist {REMOTE} rmdir /s /q {REMOTE}) & mkdir {REMOTE}\\in & mkdir {REMOTE}\\out")
    ssh(host, f"tar -xf - -C {REMOTE.replace(chr(92), '/')}/in", buf.getvalue())
    ssh(host, f'cd /d "{REMOTE_COMPILER}" && {COMPILER} /In:"{REMOTE}\\in" /Out:"{REMOTE}\\out" '
              f'/Config:{CONFIG} /Log:"{REMOTE}\\log.txt"')
    out = ssh(host, f"cd /d {REMOTE}\\out && tar -cf - .")

    result = os.path.splitext(xap)[0] + "_mdil.xap"
    with tarfile.open(fileobj=io.BytesIO(out)) as t, zipfile.ZipFile(result, "w", zipfile.ZIP_DEFLATED) as z:
        names = []
        for m in t.getmembers():
            if m.isfile():
                names.append(m.name[2:] if m.name.startswith("./") else m.name)
                z.writestr(names[-1], t.extractfile(m).read())  # forward slashes, see build.py
    if "MDILFileList.xml" not in names:
        sys.exit("MDILXAPCompile made no MDILFileList.xml, see " + REMOTE + "\\log.txt on " + host)
    return result


def main():
    if len(sys.argv) not in (2, 3):
        sys.exit(__doc__)
    xap = sys.argv[1]
    host = sys.argv[2] if len(sys.argv) == 3 else ""
    print(remote(xap, host) if host else local(xap))


if __name__ == "__main__":
    main()
