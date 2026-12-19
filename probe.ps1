$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /out:bin\Probe.exe /r:bin\NAudio.dll /r:bin\POE2FilterAudioImage.exe tests\Probe.cs
if ($LASTEXITCODE) { throw 'Probe build failed' }
.\bin\Probe.exe
if ($LASTEXITCODE) { throw 'Probe failed' }
