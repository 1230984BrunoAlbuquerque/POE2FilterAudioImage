$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$files = @('POE2FilterAudioImage.exe','POE2FilterAudioImage.Legacy.exe',
    'NAudio.dll','NAudio-LICENSE.txt','ffmpeg.exe','FFmpeg-LICENSE.txt','FFmpeg-NOTICE.txt')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$destination = Join-Path $PWD 'bin/POE2FilterAudioImage-Windows.zip'
$temp = Join-Path $PWD ("obj/package-" + [guid]::NewGuid() + ".zip")
$zip = [IO.Compression.ZipFile]::Open($temp, 'Create')
try {
    foreach ($file in $files) {
        $path = (Resolve-Path "bin/$file").Path
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$path,$file)
    }
    [void]$zip.CreateEntry('Images/')
} finally {
    $zip.Dispose()
}
Move-Item -LiteralPath $temp -Destination $destination -Force
Write-Output $destination
