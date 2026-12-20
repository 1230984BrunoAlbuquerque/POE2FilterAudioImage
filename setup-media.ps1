# Run once before building or packaging for Windows x64.
param([string]$Archive)
$ErrorActionPreference='Stop'
$dir=Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $dir | Out-Null
$version='ffmpeg-N-130314-g0fdbea2f63-win64-lgpl'
if (!$Archive) {
    $Archive=Join-Path $dir "$version.zip"
    if (!(Test-Path -LiteralPath $Archive)) {
        Invoke-WebRequest "https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/autobuild-2026-12-19-13-21/$version.zip" -OutFile $Archive
    }
}
$hash=(Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash
if ($hash -notin @('3dc3de7d251d38ad478b4d838a0d4884cf6f79364a5230995feba436cafb323d','decdab637097ff7e8ed0792801126e4e62bc9de89adbe5629f751752d7818a75')) {
    throw 'Unexpected FFmpeg archive hash.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try {
    foreach ($pair in @{'bin/ffmpeg.exe'='ffmpeg.exe';'LICENSE.txt'='FFmpeg-LICENSE.txt'}.GetEnumerator()) {
        $entry=$zip.Entries | Where-Object FullName -like "*/$($pair.Key)" | Select-Object -First 1
        if (!$entry) { throw "Missing $($pair.Key)" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $dir $pair.Value),$true)
    }
} finally { $zip.Dispose() }
Copy-Item (Join-Path $PSScriptRoot 'FFmpeg-NOTICE.txt') $dir -Force
