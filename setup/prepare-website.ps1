# Generate release HTML after the installer and its authenticated updater manifest exist.
param(
    [Parameter(Mandatory=$true)][string]$ArtifactDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..").Path
$src = (Resolve-Path -LiteralPath $ArtifactDirectory).Path
$out = [IO.Path]::GetFullPath($OutputDirectory, (Get-Location).Path)
if (Test-Path -LiteralPath $out) { throw 'Use a new preview directory; no existing website files were changed.' }
$manifestPath = Join-Path $src 'glass-update.json'
$m = Get-Content -Raw -Encoding UTF8 -LiteralPath $manifestPath | ConvertFrom-Json
$keyPath = Join-Path $root 'windows\UpdateKey.cs'
$key = [regex]::Match((Get-Content -Raw -LiteralPath $keyPath), '<RSAKeyValue>.*?</RSAKeyValue>').Value
if (!$key -or $m.version -notmatch '^\d+\.\d+\.\d+\.\d+$' -or $m.sha256 -cnotmatch '^[a-f0-9]{64}$' -or $m.bytes -le 0) { throw 'Invalid release manifest.' }
$rsa = [Security.Cryptography.RSACryptoServiceProvider]::new()
$rsa.PersistKeyInCsp = $false
try {
    $rsa.FromXmlString($key)
    $v = ([long]$m.bytes).ToString([Globalization.CultureInfo]::InvariantCulture)
    $payload = [Text.Encoding]::ASCII.GetBytes(("Glass update v1{0}{1}{0}{2}{0}{3}{0}" -f [char]10,$m.version,$m.sha256,$v))
    if (!$rsa.VerifyData($payload,'SHA256',[Convert]::FromBase64String($m.signature))) { throw 'Updater manifest signature is not valid.' }
} finally { $rsa.Dispose() }
$dist = Join-Path $root 'site\release\dist'
New-Item -ItemType Directory -Path $out | Out-Null
$generated = @('index.html','glass-update.json','Glass-1.0-Setup-x64.exe','SHA256.txt')
Get-ChildItem -LiteralPath $dist -File | Where-Object { $_.Name -notin $generated } | Copy-Item -Destination $out
& node (Join-Path $root 'site\release\build.mjs') $src $out
if ($LASTEXITCODE) { throw 'Website generation failed.' }
& node (Join-Path $root 'site\release\build.mjs') --check $src $out
if ($LASTEXITCODE) { throw 'Generated website contents do not match the release.' }
Write-Output "Website staged at $out; nothing was deployed."