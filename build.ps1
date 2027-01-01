$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force bin | Out-Null
Copy-Item vendor/NAudio-LICENSE.txt bin/ -Force
if (!(Test-Path bin/NAudio.dll) -or (Get-FileHash vendor/NAudio.dll).Hash -ne (Get-FileHash bin/NAudio.dll).Hash) {
    Copy-Item vendor/NAudio.dll bin/NAudio.dll -Force
}
$coreRefs = @("WindowsBase","PresentationCore") | ForEach-Object { "/r:$fx\WPF\$_.dll" }
$refs = $coreRefs + '/r:Microsoft.CSharp.dll' + '/r:System.Windows.Forms.dll' + "/r:$fx\WPF\PresentationFramework.dll"
$common = @('/nologo','/optimize+','/r:bin/NAudio.dll','/r:System.Drawing.dll','/codepage:65001',
    '/r:System.Security.dll','/r:System.Xaml.dll','/r:System.Runtime.Serialization.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
$core = (Get-ChildItem src/Shared,src/Backend -Recurse -Filter *.cs).FullName
# Check the backend without any frontend sources.
New-Item -ItemType Directory -Force obj | Out-Null
& "$fx/csc.exe" @common @coreRefs /target:library /out:obj/CoreCheck.dll @core
if ($LASTEXITCODE) { throw 'Backend isolation check failed' }
$files = $core + (Get-ChildItem src/Frontend -Recurse -Filter *.cs).FullName
$views = Get-ChildItem src/Frontend/Views -Filter *.xaml | ForEach-Object {
    "/resource:$($_.FullName),POE2FilterAudioImage.Frontend.Views.$($_.Name)"
}
& "$fx/csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:obj/FileReadMonitor.exe tools\FileReadMonitor\Collector.cs
if ($LASTEXITCODE) { throw 'Collector build failed' }
& .\build-overlay.cmd
if ($LASTEXITCODE) { throw 'GPU overlay build failed' }
$views = @($views) + @('/resource:obj/OverlayGPU.dll,OverlayGPU.dll','/resource:obj/FileReadMonitor.exe,FileReadMonitor.exe','/resource:update-public.cer,update-public.cer','/resource:icon/DoryaniIcon.png,Doryani.png')
$views += Get-ChildItem src/Frontend/Desktop/*.xaml | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$targets = [ordered]@{
    'POE2FilterAudioImage' = 'POE2FilterAudioImage.Desktop.EditorWindow'
    'POE2FilterAudioImage.Legacy' = 'POE2FilterAudioImage.MainWindow'
    'Tests' = 'Tests'
}
foreach ($target in $targets.Keys) {
    [string[]]$options = if ($target -eq 'Tests') { '/target:exe','tests\Tests.cs','tests\UpdateTests.cs','tests\SyncTests.cs','tools\FileReadMonitor\Collector.cs' } else { '/target:winexe','/win32icon:icon/DoryaniIcon.ico' }
    & "$fx/csc.exe" @common @views @refs "/main:$($targets[$target])" "/out:bin/$target.exe" @options @files
    if ($LASTEXITCODE) { throw "Build failed for $target" }
}
& ./bin/Tests.exe
if ($LASTEXITCODE) { throw 'Tests failed' }
& ./bin/POE2FilterAudioImage.exe --check | Out-Null
if ($LASTEXITCODE) { throw 'Editor checks failed. See obj/preview-result.txt' }
Get-Content obj/preview-result.txt
