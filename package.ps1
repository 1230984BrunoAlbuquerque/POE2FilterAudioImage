param([switch]$Release)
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
if (!$Release) { return }
$version = (Get-Item bin/POE2FilterAudioImage.exe).VersionInfo.ProductVersion
if ($version -notmatch '^\d+\.\d+(\.\d+)?$' -or (Get-Item bin/POE2FilterAudioImage.Legacy.exe).VersionInfo.ProductVersion -ne $version) { throw 'Inconsistent versions' }
$pin = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new((Resolve-Path update-public.cer).Path)
$cert = Get-Item "Cert:\CurrentUser\My\$($pin.Thumbprint)"
$key = [System.Security.Cryptography.X509Certificates.RSACertificateExtensions]::GetRSAPrivateKey($cert)
try {
    $out = Join-Path $PWD "bin/release-v$version"
    New-Item -ItemType Directory -Force $out | Out-Null
    $name = "POE2FilterAudioImage-v$version-Windows.zip"
    $archive = Join-Path $out $name
    Copy-Item $destination $archive -Force
    $manifest = [ordered]@{
        version=$version; file=$name; size=(Get-Item $archive).Length; sha256=(Get-FileHash $archive -Algorithm SHA256).Hash
    } | ConvertTo-Json -Compress
    $bytes = [Text.Encoding]::UTF8.GetBytes($manifest)
    $signature = $key.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes((Join-Path $out 'update.json'),$bytes)
    [IO.File]::WriteAllBytes((Join-Path $out 'update.sig'),$signature)
    Write-Output $out
} finally { $key.Dispose() }
