param(
    [switch]$Initialize,
    [string]$Installer,
    [string]$Output
)
$ErrorActionPreference = 'Stop'
$keyFile = Join-Path $PSScriptRoot 'UpdateKey.cs'
$parameters = [System.Security.Cryptography.CspParameters]::new(24)
$parameters.KeyContainerName = 'Glass.Release.Update.v1'
$parameters.Flags = if ($Initialize) {
    [System.Security.Cryptography.CspProviderFlags]::UseNonExportableKey
} else {
    [System.Security.Cryptography.CspProviderFlags]::UseExistingKey
}
$rsa = [System.Security.Cryptography.RSACryptoServiceProvider]::new(3072,$parameters)
$rsa.PersistKeyInCsp = $true
try {
    $public = $rsa.ToXmlString($false)
    if ($Initialize) {
        $source = 'sealed partial class Glass { const string UpdatePublicKey = @"' + $public.Replace('"','""') + '"; }'
        if (Test-Path -LiteralPath $keyFile) {
            if ((Get-Content -LiteralPath $keyFile -Raw).Trim() -ne $source) {
                throw 'The local key differs from the published update key.'
            }
        } else {
            $source | Set-Content -LiteralPath $keyFile -Encoding utf8NoBOM
        }
        Write-Output 'Glass update public key initialized.'
        if (!$Installer) { return }
    }
    if (!$Installer -or !$Output) { throw 'Supply Installer and Output.' }
    if (!(Test-Path -LiteralPath $keyFile) -or !(Get-Content -LiteralPath $keyFile -Raw).Contains($public)) {
        throw 'The update key does not match the browser.'
    }
    $file = Get-Item -LiteralPath $Installer
    $version = [version]$file.VersionInfo.FileVersion
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $bytes = $file.Length
    $message = "Glass update v1`n$version`n$hash`n$bytes`n"
    $signature = $rsa.SignData([Text.Encoding]::ASCII.GetBytes($message),'SHA256')
    @{version=$version.ToString();sha256=$hash;bytes=$bytes;signature=[Convert]::ToBase64String($signature)} |
        ConvertTo-Json -Compress | Set-Content -LiteralPath $Output -Encoding utf8NoBOM
    Write-Output "Signed update manifest for Glass $version."
} finally {
    $rsa.Dispose()
}
