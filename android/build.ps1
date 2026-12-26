param(
    [string]$Jdk = $env:JAVA_HOME,
    [string]$Tools = "$env:ANDROID_HOME\build-tools\35.0.0",
    [string]$Platform = "$env:ANDROID_HOME\platforms\android-35",
    [string]$Build = "$PSScriptRoot\build"
)
$ErrorActionPreference='Stop'
function Invoke-Checked([string]$exe) {
    if ($IsLinux) {
        $exe = $exe.Replace('\','/') -replace '\.exe$',''
        $args = @($args | ForEach-Object { if ($_ -is [string]) { $_.Replace('\','/').Replace(';',':') } else { $_ } })
    }
    & $exe @args
    if($LASTEXITCODE) {throw "Failed $exe"}
}
$Jdk=(Resolve-Path $Jdk).Path
$Tools=(Resolve-Path $Tools).Path
$Android=(Resolve-Path "$Platform\android.jar").Path
$Source=(Resolve-Path "$PSScriptRoot\..").Path
New-Item -ItemType Directory -Force $Build,"$Build\res\drawable-nodpi","$Build\classes","$Build\assets" | Out-Null
$Build=(Resolve-Path $Build).Path
Copy-Item "$Source\ui\Glass.png" "$Build\res\drawable-nodpi\glass.png" -Force
New-Item -ItemType Directory -Force "$Build\assets\ui" | Out-Null
Copy-Item "$Source\mobile\*" "$Build\assets\ui" -Force -Recurse
Copy-Item "$Source\licenses" "$Build\assets" -Force -Recurse
Push-Location $Build
try {
    Invoke-Checked "$Tools\aapt2.exe" compile --dir res -o resources.zip
    Copy-Item $Android android.jar -Force
    Copy-Item "$PSScriptRoot\AndroidManifest.xml" AndroidManifest.xml -Force
    Invoke-Checked "$Tools\aapt2.exe" link -I android.jar --manifest AndroidManifest.xml -o unsigned.apk resources.zip
    Invoke-Checked "$Jdk\bin\javac.exe" -encoding UTF-8 -source 8 -target 8 -bootclasspath "android.jar;$Tools\core-lambda-stubs.jar" -d classes "$PSScriptRoot\MainActivity.java" "$PSScriptRoot\GlassAccount.java"
    Invoke-Checked "$Jdk\bin\jar.exe" cf compiled.jar -C classes .
    Invoke-Checked "$Jdk\bin\java.exe" -cp "$Tools\lib\d8.jar" com.android.tools.r8.D8 --min-api 29 --lib $Android --output . compiled.jar
    # jar uses forward slashes inside ZIP files even for nested Windows paths.
    Invoke-Checked "$Jdk\bin\jar.exe" uf unsigned.apk classes.dex assets
    Invoke-Checked "$Tools\zipalign.exe" -f -p 4 unsigned.apk aligned.apk
    if (!(Test-Path debug.jks)) {
        Invoke-Checked "$Jdk\bin\keytool.exe" -genkeypair -keystore debug.jks -storepass android -keypass android -alias androiddebugkey -keyalg RSA -keysize 2048 -validity 3650 -dname "CN=GLASS Local Debug"
    }
    Invoke-Checked "$Jdk\bin\java.exe" -jar "$Tools\lib\apksigner.jar" sign --ks debug.jks --ks-pass pass:android --out Glass-debug.apk aligned.apk
    Invoke-Checked "$Jdk\bin\java.exe" -jar "$Tools\lib\apksigner.jar" verify --verbose Glass-debug.apk
    Invoke-Checked "$Tools\aapt2.exe" dump badging Glass-debug.apk
}finally { Pop-Location }
