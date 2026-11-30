#Requires -Version 7
<#
.SYNOPSIS
  Builds the portable Network Tester zip on the development PC (PRP 21, CLAUDE.md "Portable publish").

.DESCRIPTION
  Usage: pwsh scripts/package.ps1

  Publishes src/NetworkTester.App as a self-contained win-x64 FOLDER (not single-file, not trimmed) into
  artifacts/publish/NetworkTester, adds packaging/Remove.cmd, checks what is in the folder, and writes
  artifacts/NetworkTester-<Version>-win-x64.zip with one top-level NetworkTester\ folder, plus a .sha256 beside it.
  The version is READ from the project (dotnet msbuild -getProperty:Version); this script never writes it.
  Every path is derived from this script's own folder. ASCII only, CRLF.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root      = Split-Path -Parent $PSScriptRoot
$proj      = Join-Path $root 'src/NetworkTester.App/NetworkTester.App.csproj'
$props     = Join-Path $root 'Directory.Build.props'
$publish   = Join-Path $root 'artifacts/publish/NetworkTester'
$removeCmd = Join-Path $root 'packaging/Remove.cmd'

function Assert-Package([bool] $condition, [string] $message) {
    if (-not $condition) { throw "Package check failed: $message" }
}

# G3: nothing may run from the publish folder, and a previous publish (or a developer's data\) never ships.
$running = @(Get-Process -Name NetworkTester -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($publish, [StringComparison]::OrdinalIgnoreCase) })
if ($running.Count -gt 0) { throw "NetworkTester is running from $publish. Close it first." }
if (Test-Path -LiteralPath $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }

$propsBefore = (Get-FileHash -LiteralPath $props -Algorithm SHA256).Hash

dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false -o $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

$version = ((dotnet msbuild $proj -getProperty:Version -p:Configuration=Release) | Out-String).Trim()
if ($LASTEXITCODE -ne 0) { throw "dotnet msbuild -getProperty:Version failed ($LASTEXITCODE)" }
if ($version -notmatch '^\d+\.\d+\.\d+([-+][0-9A-Za-z.-]+)?$') { throw "Unexpected Version '$version'" }

Copy-Item -LiteralPath $removeCmd -Destination $publish

# Content checks: fail loudly, never fix silently.
$must = @(
    'NetworkTester.exe', 'NetworkTester.dll', 'NetworkTester.runtimeconfig.json', 'NetworkTester.deps.json', 'Remove.cmd',
    'coreclr.dll', 'PresentationFramework.dll', 'e_sqlite3.dll', 'libSkiaSharp.dll', 'ScottPlot.WPF.dll')
foreach ($name in $must) {
    Assert-Package (Test-Path -LiteralPath (Join-Path $publish $name) -PathType Leaf) "$name is missing from $publish"
}
Assert-Package (-not (Test-Path -LiteralPath (Join-Path $publish 'data'))) "a data folder is in $publish"
$mustNot = @('*.db', '*.db-wal', '*.db-shm', 'identity.key', 'startup-error.txt', 'appsettings*.json', 'NetworkTester.Spike*', 'NetworkTester*.xml', '*.bundle')
foreach ($pattern in $mustNot) {
    $found = @(Get-ChildItem -LiteralPath $publish -Recurse -Force -Filter $pattern)
    Assert-Package ($found.Count -eq 0) ("{0} must not ship: {1}" -f $pattern, (($found | ForEach-Object { $_.Name }) -join ', '))
}
# Self-contained: the runtimeconfig names the frameworks it carries; a framework-dependent one only references them.
$runtimeConfig = Get-Content -LiteralPath (Join-Path $publish 'NetworkTester.runtimeconfig.json') -Raw | ConvertFrom-Json
Assert-Package ($null -ne $runtimeConfig.runtimeOptions.PSObject.Properties['includedFrameworks']) 'the runtimeconfig is not self-contained (no includedFrameworks)'
# Not single-file (G1): the app's own code sits in NetworkTester.dll next to a small apphost, never bundled into the exe.
$exeLength = (Get-Item -LiteralPath (Join-Path $publish 'NetworkTester.exe')).Length
Assert-Package ($exeLength -lt 2MB) "NetworkTester.exe is $exeLength bytes: it looks like a single-file bundle"

$zipName = "NetworkTester-$version-win-x64.zip"
$zip = Join-Path $root "artifacts/$zipName"
$hashFile = "$zip.sha256"
if (Test-Path -LiteralPath $zip) {
    Remove-Item -LiteralPath $zip
    Write-Host "artifacts/$zipName already existed and was replaced."   # G19: same version rebuilt, never a suffix
}
if (Test-Path -LiteralPath $hashFile) { Remove-Item -LiteralPath $hashFile }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($publish, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath $hashFile -Value ($hash + '  ' + $zipName) -Encoding ascii

# The zip holds one top-level NetworkTester\ folder with the exe and Remove.cmd at its top.
$archive = [System.IO.Compression.ZipFile]::OpenRead($zip)
try {
    $tops = @($archive.Entries | ForEach-Object { ($_.FullName -replace '\\', '/').Split('/')[0] } | Sort-Object -Unique)
    $names = @($archive.Entries | ForEach-Object { $_.FullName -replace '\\', '/' })
    $count = $archive.Entries.Count
} finally {
    $archive.Dispose()
}
Assert-Package ($tops.Count -eq 1 -and $tops[0] -eq 'NetworkTester') ("the zip's top level is not one NetworkTester folder: {0}" -f ($tops -join ', '))
Assert-Package ($names -contains 'NetworkTester/NetworkTester.exe') 'NetworkTester.exe is not at the top of the zip folder'
Assert-Package ($names -contains 'NetworkTester/Remove.cmd') 'Remove.cmd is not at the top of the zip folder'

if ((Get-FileHash -LiteralPath $props -Algorithm SHA256).Hash -ne $propsBefore) { throw 'Directory.Build.props changed during packaging' }
$megabytes = [math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1)
Write-Host "Packaged artifacts/$zipName (version $version, $count files, $megabytes MB); SHA-256 $hash"
