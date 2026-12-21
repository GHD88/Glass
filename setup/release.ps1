# Run in PowerShell 7. Build into a fresh directory, never over a running installation.
param(
    [Parameter(Mandatory=$true)][string]$Destination,
    [string]$SigningThumbprint,
    [uri]$TimestampUrl,
    [string]$SignTool
)
$ErrorActionPreference = 'Stop'
if ($SigningThumbprint -and !$TimestampUrl) { throw 'Supply a trusted timestamp service with the signing certificate.' }
if (!$SigningThumbprint -and ($TimestampUrl -or $SignTool)) { throw 'Supply SigningThumbprint to enable signing.' }
$root = (Resolve-Path "$PSScriptRoot\..").Path
$dest = [IO.Path]::GetFullPath($Destination, (Get-Location).Path)
if (Test-Path -LiteralPath $dest) { throw 'Choose a new release directory.' }
$payload = Join-Path $dest 'payload'
$qa = Join-Path $dest 'qa'
$site = Join-Path $dest 'website'
New-Item -ItemType Directory -Path $dest,$qa,$site | Out-Null
& "$root\windows\build.ps1" -Destination $payload
Copy-Item -LiteralPath "$PSScriptRoot\Installed.md" -Destination "$payload\README.md" -Force
Remove-Item -LiteralPath "$payload\ROADMAP.md"
if ($env:GLASS_RELEASE_ORIGIN) {
    $origin = [uri]$env:GLASS_RELEASE_ORIGIN
    if ($origin.Scheme -ne 'https' -or $origin.UserInfo -or $origin.AbsolutePath -ne '/' -or $origin.Query -or $origin.Fragment) { throw 'Enter the HTTPS origin only.' }
    $origin.GetLeftPart([UriPartial]::Authority) | Set-Content -LiteralPath "$payload\glass-server.txt" -Encoding ascii
}
if ($SigningThumbprint) {
    $signOptions = @{Thumbprint=$SigningThumbprint;TimestampUrl=$TimestampUrl}
    if ($SignTool) { $signOptions.SignTool=$SignTool }
    & "$root\windows\sign-release.ps1" -BrowserFolder $payload @signOptions
}
$installer = 'Glass-1.0-Setup-x64.exe'
$file = Join-Path $dest $installer
& "$PSScriptRoot\build.ps1" -Browser $payload -Output $file
if ($SigningThumbprint) {
    & "$root\windows\sign-release.ps1" -File $file @signOptions
    # Installers contain the already signed browser binary.
    $browserSignature = Get-AuthenticodeSignature -LiteralPath "$payload\Glass.exe"
    $setupSignature = Get-AuthenticodeSignature -LiteralPath $file
    if ($browserSignature.Status -ne 'Valid' -or $setupSignature.Status -ne 'Valid' -or
        $browserSignature.SignerCertificate.Thumbprint -ne $setupSignature.SignerCertificate.Thumbprint) { throw 'Publisher verification failed.' }
}
$run = Start-Process -FilePath $file -ArgumentList '--verify' -WorkingDirectory $qa -WindowStyle Hidden -Wait -PassThru
if ($run.ExitCode -ne 0) {
    $failure = Join-Path $qa 'SetupError.log'
    if (Test-Path -LiteralPath $failure) { Get-Content -LiteralPath $failure }
    throw "Setup verification failed with code $($run.ExitCode)"
}
Get-ChildItem -LiteralPath "$root\site\release\dist" -File | Where-Object { $_.Extension -ne '.exe' } | Copy-Item -Destination $site
Copy-Item -LiteralPath $file -Destination $site
$hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
"$hash  $installer" | Set-Content -LiteralPath "$site\SHA256.txt" -Encoding ascii
$size = ((Get-Item -LiteralPath $file).Length / 1MB).ToString('F1',[Globalization.CultureInfo]::GetCultureInfo('ru-RU'))
$html = Get-Content -Raw -Encoding utf8 -LiteralPath "$site\index.html"
if ($SigningThumbprint) {
    $html = $html.Replace('Без цифровой подписи','Подписанный установщик')
    $html = $html.Replace('Выпуск 1.0 не имеет цифровой подписи. Windows может показать предупреждение о неизвестном издателе.','Установщик подписан проверяемым сертификатом издателя. Windows может показывать предупреждение для нового приложения.')
    $html = $html.Replace('без цифровой подписи. Устанавливайте обновления вручную.','с цифровой подписью. Устанавливайте обновления вручную.')
}
($html -replace '\d+,\d+ МБ', "$size МБ") | Set-Content -Encoding utf8NoBOM -NoNewline -LiteralPath "$site\index.html"
[IO.Compression.ZipFile]::CreateFromDirectory($site,"$dest\Glass-1.0-Website.zip")
Write-Output "Verified $installer ($hash) and prepared the site in $site."
