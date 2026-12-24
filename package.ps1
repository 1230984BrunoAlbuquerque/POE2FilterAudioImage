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
    # Preserve the entry list accepted by 0.8.1. Sign the ZIP through the
    # comment length field, then append a fixed-size ASCII envelope.
    $commentSize = 4096
    Copy-Item $destination $temp
    try {
        $stream = [IO.File]::Open($temp,'Open','ReadWrite','None')
        try {
            $stream.Position = $stream.Length - 22
            $reader = [IO.BinaryReader]::new($stream)
            if ($reader.ReadUInt32() -ne 0x06054b50) { throw 'Missing ZIP end record' }
            $stream.Position = $stream.Length - 2
            if ($reader.ReadUInt16() -ne 0) { throw 'Unexpected ZIP comment' }
            $stream.Position -= 2
            $stream.Write([BitConverter]::GetBytes([uint16]$commentSize),0,2)
            $stream.Position = 0
            $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
            $entries = foreach ($file in $files) {
                [ordered]@{name=$file; sha256=(Get-FileHash "bin/$file" -Algorithm SHA256).Hash}
            }
            $payload = [ordered]@{
                version=$version; file=$name; size=$stream.Length+$commentSize; sha256=$hash; entries=$entries
            } | ConvertTo-Json -Compress -Depth 4
            $data = [Text.Encoding]::UTF8.GetBytes($payload)
            $sig = $key.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
            $comment = 'POE2-v1.' + [Convert]::ToBase64String($data) + '.' + [Convert]::ToBase64String($sig)
            if ($comment.Length -gt $commentSize) { throw 'Update manifest exceeds ZIP comment limit' }
            $stream.Position = $stream.Length
            $stream.Write([Text.Encoding]::ASCII.GetBytes($comment.PadRight($commentSize)),0,$commentSize)
        } finally { $stream.Dispose() }
        Move-Item -LiteralPath $temp -Destination $archive -Force
    } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp } }
    Write-Output $archive
    # Only the bridge release needs detached metadata for old clients.
    if ($version -ne '0.8.2') { return }
    $manifest = [ordered]@{
        version=$version; file=$name; size=(Get-Item $archive).Length; sha256=(Get-FileHash $archive -Algorithm SHA256).Hash
    } | ConvertTo-Json -Compress
    $bytes = [Text.Encoding]::UTF8.GetBytes($manifest)
    $signature = $key.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes((Join-Path $out 'update.json'),$bytes)
    [IO.File]::WriteAllBytes((Join-Path $out 'update.sig'),$signature)
    Write-Output $out
} finally { $key.Dispose() }
