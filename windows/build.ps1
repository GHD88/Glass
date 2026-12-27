param([string]$Destination = "$PSScriptRoot\..\dist", [string]$Sdk = "$PSScriptRoot\..\packages\WebView2", [switch]$TestBuild)
$ErrorActionPreference = 'Stop'
if (!(Test-Path "$Sdk\lib\net462\Microsoft.Web.WebView2.Core.dll")) {
    $package = "$Sdk.zip"
    New-Item -ItemType Directory -Force $Sdk | Out-Null
    Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg' -OutFile $package
    if ((Get-FileHash $package).Hash -ne 'CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B') {throw 'WebView2 SDK hash mismatch'}
    Expand-Archive -LiteralPath $package -DestinationPath $Sdk -Force
}
New-Item -ItemType Directory -Force $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
Copy-Item -Path "$PSScriptRoot\..\ui", "$PSScriptRoot\..\licenses" -Destination $Destination -Recurse -Force
# Original images stay in source. Violet.png is also used by the WinForms installer.
foreach($name in 'Ocean','Rose','Orange','Emerald'){
    $original=Join-Path $Destination ("ui\wall\"+$name+".png")
    $optimized=Join-Path $Destination ("ui\wall\"+$name+".webp")
    if(!(Test-Path -LiteralPath $optimized)){throw "Missing WebP wallpaper $name"}
    if(Test-Path -LiteralPath $original){Remove-Item -LiteralPath $original}
}
Copy-Item -Path "$PSScriptRoot\filters" -Destination $Destination -Recurse -Force
Copy-Item -Path "$PSScriptRoot\..\README.md","$PSScriptRoot\..\Wallpapers.md" -Destination $Destination -Force
Copy-Item "$PSScriptRoot\..\LICENSE" $Destination -Force
$refs = @('System.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Core.dll','System.Net.Http.dll','Microsoft.CSharp.dll','System.IO.Compression.dll','System.Security.dll')
$refs += "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\System.Speech.dll"
# Windows built-in OCR; metadata is part of Windows, no external binaries.
$refs += "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll"
$refs += "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Runtime.dll"
foreach($contract in 'Media','Foundation','Storage','Graphics','Globalization'){$refs += "$env:WINDIR\System32\WinMetadata\Windows.$contract.winmd"}

Copy-Item "$PSScriptRoot\..\ROADMAP.md" $Destination -Force
foreach ($component in 'Core','WinForms') {
    $lib = "Microsoft.Web.WebView2.$component.dll"
    Copy-Item "$Sdk\lib\net462\$lib" $Destination -Force
    $refs += "$Destination\$lib"
}
Copy-Item "$Sdk\runtimes\win-x64\native\WebView2Loader.dll" $Destination -Force
$parameters = @('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',"/win32icon:$PSScriptRoot\Glass.ico","/win32manifest:$PSScriptRoot\Glass.manifest","/out:$Destination\Glass.exe")
foreach($ref in $refs) { $parameters += "/reference:$ref" }
if ($TestBuild) {
    $parameters += '/define:TEST'
    foreach($lib in 'UIAutomationClient.dll','UIAutomationTypes.dll','WindowsBase.dll'){
       $parameters += "/reference:$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\$lib"
    }
}
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @parameters "$PSScriptRoot\*.cs"
if ($LASTEXITCODE) {throw 'Glass compilation failed'}
Write-Output "$Destination\Glass.exe"
