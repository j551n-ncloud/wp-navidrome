# Turns the raw MSBuild XAP into a side-loadable one for a physical phone.
#
# The WP8.1 build emits a .xap that AppDeployCmd *cannot* load: it fails with
# "The manifest could not be loaded and may not be valid." Two changes fix it,
# and only these two (verified by diffing a working deployable XAP against the
# raw build):
#   1. Remove AppxManifest.xml  (its presence makes AppDeployCmd treat the XAP
#      as an appx and choke on the manifest).
#   2. In WMAppManifest.xml set AppPlatformVersion "8.1" -> "8.0".
# Everything else (DLLs, assets, WMAppManifest contents) is left untouched.
#
# Usage: powershell -ExecutionPolicy Bypass -File make-deployable.ps1 <path-to.xap>
# Output: <same-name>_deploy.xap next to the input, printed on stdout.
param([Parameter(Mandatory = $true)][string]$Xap)

$ErrorActionPreference = 'Stop'
$dir  = [IO.Path]::GetDirectoryName((Resolve-Path $Xap))
$name = [IO.Path]::GetFileNameWithoutExtension($Xap)
$out  = [IO.Path]::Combine($dir, $name + '_deploy.xap')
Copy-Item $Xap $out -Force

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::Open($out, 'Update')
try {
    $appx = $zip.GetEntry('AppxManifest.xml')
    if ($appx) { $appx.Delete() }

    $wm = $zip.GetEntry('WMAppManifest.xml')
    $reader = New-Object IO.StreamReader($wm.Open())
    $text = $reader.ReadToEnd(); $reader.Close()
    $text = $text -replace 'AppPlatformVersion="8\.1"', 'AppPlatformVersion="8.0"'
    $wm.Delete()
    $entry = $zip.CreateEntry('WMAppManifest.xml')
    $writer = New-Object IO.StreamWriter($entry.Open())
    $writer.Write($text); $writer.Close()
}
finally { $zip.Dispose() }

Write-Output $out
