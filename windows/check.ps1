param(
    [string]$Sdk = "$PSScriptRoot\..\packages\WebView2",
    [string]$Output = "$PSScriptRoot\..\checks",
    [switch]$Online,
    [switch]$Modes
)
$ErrorActionPreference = 'Stop'
$folder = Join-Path $Output ([Guid]::NewGuid().ToString("N"))
& "$PSScriptRoot\build.ps1" -TestBuild -Sdk $Sdk -Destination $folder
$folder = (Resolve-Path $folder).Path
function Invoke-GlassTest([string]$options,[string]$expected) {
    if ($options -eq '--reopen' -and $env:GLASS_TEST_MOCK) {
        $env:GLASS_SAMPLE=(New-Item -ItemType Directory -Force "$folder/testing/SampleProfiles/Google/Chrome/User Data/Default").FullName
        python -c "import sqlite3,os; db=sqlite3.connect(os.path.join(os.environ['GLASS_SAMPLE'],'History'));db.execute('CREATE TABLE urls(url,title,last_visit_time)');db.execute('INSERT INTO urls VALUES(?,?,?)',('https://visit.invalid','Visit test',13344473600000000));db.commit();db.close()"
    }
    $params = @{FilePath=(Join-Path $folder 'Glass.exe'); WindowStyle='Hidden'; PassThru=$true}
    if ($options) { $params.ArgumentList = $options }
    $process = Start-Process @params
    if (!$process.WaitForExit(240000)) {throw "Test timeout $($process.Id)"}
    if (Test-Path "$folder\failure.txt") {throw (Get-Content "$folder\failure.txt" -Raw)}
    if ((Get-Content "$folder\run.log" -Tail 1) -ne $expected) {throw "Check run.log in $folder"}
}
if ($Modes) {
    Invoke-GlassTest '--mode-check' 'Modes done'
} elseif ($Online) {
    Invoke-GlassTest '--online' 'done'
} else {
    Invoke-GlassTest '' 'Desktop done'
    Start-Sleep -Seconds 2
    Invoke-GlassTest '--reopen' 'Restart done'
    Invoke-GlassTest '--private' 'Desktop done'
}
Get-Content "$folder\run.log"
Write-Output "Output $folder"
