param([switch]$Initialize,[string]$Backup)
$ErrorActionPreference='Stop'
$public=Join-Path $PSScriptRoot 'update-public.cer'
$label='POE2FilterAudioImage Updates'
if($Initialize) {
    if(Test-Path $public){throw 'Public key already pinned.'}
    $keys=@(Get-ChildItem Cert:\CurrentUser\My | Where-Object FriendlyName -eq $label)
    if($keys.Count -gt 1){throw 'Multiple signing identities.'}
    $cert=if($keys.Count){$keys[0]}else{
        New-SelfSignedCertificate -Type Custom -Subject "CN=$label" -FriendlyName $label -KeyAlgorithm RSA -KeyLength 3072 -KeyUsage DigitalSignature -KeyExportPolicy ExportableEncrypted -HashAlgorithm SHA256 -Provider 'Microsoft Software Key Storage Provider' -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(15)
    }
    Export-Certificate -Cert $cert -FilePath $public -NoClobber | Out-Null
}
$pinned=[System.Security.Cryptography.X509Certificates.X509Certificate2]::new($public)
$cert=Get-Item "Cert:\CurrentUser\My\$($pinned.Thumbprint)"
if(!$cert.HasPrivateKey){throw 'Missing private key.'}
if($Backup) {
    $target=[IO.Path]::GetFullPath($Backup)
    if($target.StartsWith($PSScriptRoot+'\',[StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetExtension($target) -ne '.pfx'){throw 'Choose a .pfx file outside the repository.'}
    $password=Read-Host 'Backup password' -AsSecureString
    if($password.Length -lt 12){throw 'Use at least 12 characters.'}
    Export-PfxCertificate -Cert $cert -FilePath $target -Password $password -CryptoAlgorithmOption AES256_SHA256 -NoClobber | Out-Null
}
Write-Output $cert.Thumbprint
