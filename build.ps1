$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force bin | Out-Null
Copy-Item vendor/NAudio-LICENSE.txt bin/ -Force
if (!(Test-Path bin/NAudio.dll) -or (Get-FileHash vendor/NAudio.dll).Hash -ne (Get-FileHash bin/NAudio.dll).Hash) {
    Copy-Item vendor/NAudio.dll bin/NAudio.dll -Force
}
$coreRefs = @("WindowsBase","PresentationCore") | ForEach-Object { "/r:$fx\WPF\$_.dll" }
$refs = $coreRefs + "/r:$fx\WPF\PresentationFramework.dll"
$common = @('/nologo','/optimize+','/r:bin/NAudio.dll','/r:System.Drawing.dll','/codepage:65001',
    '/r:System.Xaml.dll','/r:System.Runtime.Serialization.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
$core = (Get-ChildItem src/Shared,src/Backend -Recurse -Filter *.cs).FullName
# Check the backend without any frontend sources. The release still ships one app executable.
New-Item -ItemType Directory -Force obj | Out-Null
& "$fx/csc.exe" @common @coreRefs /target:library /out:obj/CoreCheck.dll @core
if ($LASTEXITCODE) { throw 'Backend isolation check failed' }
$files = $core + (Get-ChildItem src/Frontend -Recurse -Filter *.cs).FullName
$views = Get-ChildItem src/Frontend/Views -Filter *.xaml | ForEach-Object {
    "/resource:$($_.FullName),POE2FilterAudioImage.Frontend.Views.$($_.Name)"
}
foreach ($target in 'POE2FilterAudioImage','Tests') {
    [string[]]$options = if ($target -eq 'Tests') { '/target:exe','/main:Tests','tests\Tests.cs' } else { '/target:winexe','/win32icon:icon/DoryaniIcon.ico' }
    & "$fx\csc.exe" @common @views @refs "/out:bin\$target.exe" @options @files
    if ($LASTEXITCODE) { throw "Erro ao compilar $target" }
}
& .\bin\Tests.exe
if ($LASTEXITCODE) { throw 'Testes falharam' }


