#!/usr/bin/env python3
"""Precompile a XAP to MDIL on the Windows build PC, so the app starts fast on the phone.

Usage: python3 tools/macbuild/precompile.py <app.xap> <ssh host>

Prints the path of the new XAP (<app>_mdil.xap). Without MDIL, the phone compiles
every method at first use on each app start (JIT), and all pages load slowly.
AppDeployCmd does this step on its own; wpdeploy does not, so the Mac does it here.

The build PC needs the Windows Phone 8.1 SDK (MDILXAPCompile.exe). Only the compile
step runs there. The XAP contains a MDILFileList.xml afterwards, so the phone takes
the precompiled DLLs as they are.
"""

import io
import os
import subprocess
import sys
import tarfile
import zipfile

REMOTE = r"C:\build\mdil"
COMPILER = r"C:\Program Files (x86)\Microsoft SDKs\Windows Phone\v8.1\Tools\AppDeploy\MdilXapCompilev8.0"


def ssh(host, command, data=None):
    r = subprocess.run(["ssh", host, command], input=data, capture_output=True)
    if r.returncode:
        sys.stderr.write(r.stdout.decode("cp850", "replace")[-2000:] + r.stderr.decode("utf-8", "replace"))
        sys.exit(f"Remote command failed: {command}")
    return r.stdout


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    xap, host = sys.argv[1], sys.argv[2]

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
    ssh(host, f'cd /d "{COMPILER}" && MDILXAPCompile.exe /In:"{REMOTE}\\in" /Out:"{REMOTE}\\out" '
              f'/Config:MDILXapCompileInput.xml /Log:"{REMOTE}\\log.txt"')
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
    print(result)


if __name__ == "__main__":
    main()
