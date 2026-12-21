param(
    [Parameter(Mandatory, ParameterSetName='Browser')][string]$BrowserFolder,
    [Parameter(Mandatory, ParameterSetName='File')][string]$File,
    [Parameter(Mandatory)][string]$Thumbprint,
    [Parameter(Mandatory)][uri]$TimestampUrl,
    [string]$SignTool
)
$ErrorActionPreference = 'Stop'
if ($TimestampUrl.Scheme -ne 'https' -or $Thumbprint -notmatch '^[0-9a-fA-F]{40}$') { throw 'Invalid signing parameters' }
$cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$Thumbprint" -ErrorAction SilentlyContinue
if (!$cert -or !$cert.HasPrivateKey) { throw 'The selected publisher certificate is missing a private key in CurrentUser\My.' }
if ($cert.NotAfter -le (Get-Date) -or $cert.NotBefore -gt (Get-Date)) { throw 'The selected publisher certificate is outside its validity period.' }
if ($cert.EnhancedKeyUsageList.ObjectId -notcontains '1.3.6.1.5.5.7.3.3') { throw 'The selected certificate is not a code-signing certificate.' }
if ($cert.Subject -eq $cert.Issuer) { throw 'Self-signed certificates are for local testing and cannot be used for this public release.' }
if (!$SignTool) { $SignTool = (Get-Command signtool.exe -CommandType Application).Source }
$signer = (Resolve-Path -LiteralPath $SignTool).Path
$target = if ($PSCmdlet.ParameterSetName -eq 'Browser') { Join-Path $BrowserFolder 'Glass.exe' } else { $File }
$target = (Resolve-Path -LiteralPath $target).Path
& $signer sign /sha1 $Thumbprint /fd SHA256 /tr $TimestampUrl.AbsoluteUri /td SHA256 $target
if ($LASTEXITCODE) { throw 'Signing failed' }
& $signer verify /pa /v $target
if ($LASTEXITCODE) { throw 'Verification failed' }
$signature = Get-AuthenticodeSignature -LiteralPath $target
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $Thumbprint -or !$signature.TimeStamperCertificate) {
    throw 'The signature is not trusted, has an unexpected publisher, or is missing its timestamp.'
}
Write-Output "Verified public signature: $target"
