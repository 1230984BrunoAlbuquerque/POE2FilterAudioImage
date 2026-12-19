$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
New-Item -ItemType Directory -Force bin | Out-Null
Copy-Item vendor/NAudio-LICENSE.txt bin/ -Force
Copy-Item vendor/NAudio.dll bin/NAudio.dll -Force
$refs = @("WindowsBase","PresentationCore","PresentationFramework") | ForEach-Object { "/r:$fx\WPF\$_.dll" }
$files = (Get-ChildItem src -Recurse -Filter *.cs).FullName
foreach ($target in 'POE2FilterAudioImage','Tests') {
    [string[]]$options = if ($target -eq 'Tests') { '/target:exe','/main:Tests','tests\Tests.cs' } else { ,'/target:winexe' }
    & "$fx\csc.exe" /nologo /optimize+ /r:bin/NAudio.dll /r:System.Drawing.dll /codepage:65001 /r:System.Xaml.dll /r:System.Runtime.Serialization.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll @refs "/out:bin\$target.exe" @options @files
    if ($LASTEXITCODE) { throw "Erro ao compilar $target" }
}
& .\bin\Tests.exe
if ($LASTEXITCODE) { throw 'Testes falharam' }


