param([Parameter(Mandatory=$true)][string]$Browser,[Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference='Stop'
$root = (Resolve-Path $Browser).Path
$outPath = [IO.Path]::GetFullPath($Output, (Get-Location).Path)
$zip = "$outPath.$([Guid]::NewGuid().ToString('N')).payload.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($root,$zip)
$bootstrap = "$PSScriptRoot\..\packages\MicrosoftEdgeWebview2Setup.exe"
if (!(Test-Path -LiteralPath $bootstrap)) {Invoke-WebRequest 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile $bootstrap}
$sig=Get-AuthenticodeSignature -LiteralPath $bootstrap
if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch '^CN=Microsoft Corporation,'){throw 'Invalid WebView2 bootstrapper signature'}
$opts = @("/resource:$bootstrap,WebView2.exe",'/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',"/win32icon:$PSScriptRoot\..\windows\Glass.ico","/win32manifest:$PSScriptRoot\..\windows\Glass.manifest","/out:$outPath","/resource:$zip,Glass.zip")
foreach($ref in 'System','System.Core','System.Windows.Forms','Microsoft.CSharp','System.Drawing','System.IO.Compression','System.IO.Compression.FileSystem','System.Net.Http','System.Web.Extensions'){
    $opts += "/reference:$ref.dll"
}
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @opts "$PSScriptRoot\Setup.cs" "$PSScriptRoot\Design.cs" "$PSScriptRoot\Removal.cs"
if ($LASTEXITCODE) {throw 'Installer compilation failed'}
Remove-Item -LiteralPath $zip
Write-Output $outPath
