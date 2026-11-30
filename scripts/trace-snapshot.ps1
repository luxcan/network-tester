<#
.SYNOPSIS
  Before/after snapshot of the places outside a portable folder where a program could leave a trace (PRP 01, reused by PRP 21).

.DESCRIPTION
  Usage:
    pwsh scripts/trace-snapshot.ps1 -Save <before.json> [-Depth 3]
    pwsh scripts/trace-snapshot.ps1 -Compare <before.json> -Program <path-to-exe> [-Out <diff.json>] [-Depth 3]

  Watched, read-only: %LOCALAPPDATA%, %APPDATA%, %PROGRAMDATA%, %TEMP% (file list with LastWriteTimeUtc and length,
  depth-limited; access-denied folders are skipped and COUNTED), the user and common Startup folders and Start Menu
  Programs, HKCU\Software and HKLM\SOFTWARE key names (two levels), HKCU Run and RunOnce values, Windows Firewall rules
  whose program equals -Program (case-insensitive, environment variables expanded), Application/System event-log
  entries since the snapshot whose provider or message names the program, the CurrentUser\My and CurrentUser\Root
  certificate stores, and %APPDATA%\Microsoft\Crypto\Keys and \RSA (names).

  The diff lists added / changed / removed entries per location. An entry is ATTRIBUTED when its path or name contains
  the program's file name, its product name or -Label, or it is a key container or certificate created inside the
  window; everything else is "unattributed (review)" - other processes write to %TEMP% and %LOCALAPPDATA% all the time.
  Windows' own records that a program ran (Prefetch, AppCompat, BAM, MuiCache, UserAssist) are listed separately as
  "OS run records": they exist for every program and are not app residue (PRP 01 G14).

  ASCII only, CRLF, no external modules, no admin needed (locations that need admin are reported as skipped).
  Works in Windows PowerShell 5.1 and PowerShell 7.
#>
[CmdletBinding(DefaultParameterSetName = 'Save')]
param(
    [Parameter(ParameterSetName = 'Save', Mandatory = $true)] [string] $Save,
    [Parameter(ParameterSetName = 'Compare', Mandatory = $true)] [string] $Compare,
    [Parameter(ParameterSetName = 'Compare', Mandatory = $true)] [string] $Program,
    [Parameter(ParameterSetName = 'Compare')] [string] $Out,
    [Parameter(ParameterSetName = 'Compare')] [string] $Label = '',
    [int] $Depth = 3
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3

function Get-FileEntries([string] $root, [int] $maxDepth, [ref] $skipped) {
    $entries = @{}
    if (-not $root -or -not (Test-Path -LiteralPath $root)) { return $entries }
    $queue = New-Object System.Collections.Generic.Queue[object]
    $queue.Enqueue(@($root, 0))
    while ($queue.Count -gt 0) {
        $item = $queue.Dequeue()
        $folder = $item[0]; $level = $item[1]
        try {
            $children = [System.IO.Directory]::GetFileSystemEntries($folder)
        } catch {
            $skipped.Value++
            continue
        }
        foreach ($child in $children) {
            try {
                $info = New-Object System.IO.FileInfo($child)
                if (($info.Attributes -band [System.IO.FileAttributes]::Directory) -ne 0) {
                    if (($info.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -eq 0 -and $level + 1 -lt $maxDepth) {
                        $queue.Enqueue(@($child, ($level + 1)))
                    }
                    $entries[$child + '\'] = 'dir'
                } else {
                    $entries[$child] = '{0}|{1}' -f $info.LastWriteTimeUtc.Ticks, $info.Length
                }
            } catch {
                $skipped.Value++
            }
        }
    }
    return $entries
}

function Get-RegistryNames([string] $path, [int] $levels) {
    $names = @{}
    try {
        foreach ($key in Get-ChildItem -LiteralPath $path -ErrorAction Stop) {
            $names[$key.Name] = 'key'
            if ($levels -gt 1) {
                try {
                    foreach ($sub in Get-ChildItem -LiteralPath $key.PSPath -ErrorAction Stop) { $names[$sub.Name] = 'key' }
                } catch { $names[$key.Name + ' (subkeys skipped)'] = 'skipped' }
            }
        }
    } catch { $names[$path + ' (skipped)'] = 'skipped' }
    return $names
}

function Get-RegistryValues([string] $path) {
    $values = @{}
    try {
        $item = Get-Item -LiteralPath $path -ErrorAction Stop
        foreach ($name in $item.GetValueNames()) { $values[$path + '\' + $name] = [string]$item.GetValue($name) }
    } catch { }
    return $values
}

function Get-CertificateEntries([string] $store) {
    $entries = @{}
    foreach ($cert in Get-ChildItem -LiteralPath $store) { $entries[$store + '\' + $cert.Thumbprint] = $cert.Subject }
    return $entries
}

function Get-Snapshot([int] $maxDepth) {
    $skipped = 0
    $locations = [ordered]@{}
    $roots = [ordered]@{
        'LOCALAPPDATA' = $env:LOCALAPPDATA
        'APPDATA'      = $env:APPDATA
        'PROGRAMDATA'  = $env:ProgramData
        'TEMP'         = $env:TEMP
        'Startup (user)'   = [Environment]::GetFolderPath('Startup')
        'Startup (common)' = [Environment]::GetFolderPath('CommonStartup')
        'Start Menu Programs (user)'   = [Environment]::GetFolderPath('Programs')
        'Start Menu Programs (common)' = [Environment]::GetFolderPath('CommonPrograms')
        'Crypto Keys'  = Join-Path $env:APPDATA 'Microsoft\Crypto\Keys'
        'Crypto RSA'   = Join-Path $env:APPDATA 'Microsoft\Crypto\RSA'
    }
    foreach ($name in $roots.Keys) {
        $levels = if ($name -like 'Crypto*') { 3 } else { $maxDepth }
        $locations[$name] = Get-FileEntries $roots[$name] $levels ([ref]$skipped)
    }
    $locations['HKCU\Software'] = Get-RegistryNames 'HKCU:\Software' 2
    $locations['HKLM\SOFTWARE'] = Get-RegistryNames 'HKLM:\SOFTWARE' 2
    $run = @{}
    foreach ($path in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce') {
        (Get-RegistryValues $path).GetEnumerator() | ForEach-Object { $run[$_.Key] = $_.Value }
    }
    $locations['HKCU Run/RunOnce'] = $run
    $locations['Cert:CurrentUser\My'] = Get-CertificateEntries 'Cert:\CurrentUser\My'
    $locations['Cert:CurrentUser\Root'] = Get-CertificateEntries 'Cert:\CurrentUser\Root'
    return [ordered]@{
        TakenUtc  = [DateTime]::UtcNow.ToString('o')
        Skipped   = $skipped
        Locations = $locations
    }
}

function Get-FirewallRulesFor([string] $exe) {
    $wanted = [System.IO.Path]::GetFullPath($exe)
    $found = @()
    try {
        $policy = New-Object -ComObject HNetCfg.FwPolicy2
        foreach ($rule in $policy.Rules) {
            if ($rule.ApplicationName) {
                $expanded = [Environment]::ExpandEnvironmentVariables($rule.ApplicationName)
                if ([string]::Equals($expanded, $wanted, [StringComparison]::OrdinalIgnoreCase)) {
                    $found += ('{0} dir={1} proto={2} action={3} profiles={4}' -f $rule.Name, $rule.Direction, $rule.Protocol, $rule.Action, $rule.Profiles)
                }
            }
        }
    } catch { $found += 'firewall rules not readable: ' + $_.Exception.Message }
    return ,$found
}

function Get-EventsFor([DateTime] $sinceUtc, [string[]] $needles) {
    $found = @()
    foreach ($log in 'Application', 'System') {
        try {
            $events = Get-WinEvent -FilterHashtable @{ LogName = $log; StartTime = $sinceUtc.ToLocalTime() } -ErrorAction Stop
        } catch { continue }
        foreach ($e in $events) {
            $text = '' + $e.ProviderName + ' ' + $e.Message
            foreach ($needle in $needles) {
                if ($needle -and $text.IndexOf($needle, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                    $found += ('{0} {1} id {2} {3}' -f $log, $e.TimeCreated.ToUniversalTime().ToString('o'), $e.Id, $e.ProviderName)
                    break
                }
            }
        }
    }
    return ,$found
}

function Get-OsRunRecords([string[]] $needles) {
    $records = @()
    $prefetch = Join-Path $env:SystemRoot 'Prefetch'
    try {
        foreach ($file in [System.IO.Directory]::GetFiles($prefetch)) {
            foreach ($needle in $needles) { if ($needle -and $file.IndexOf($needle, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $records += 'Prefetch: ' + [System.IO.Path]::GetFileName($file); break } }
        }
    } catch { $records += 'Prefetch: skipped (needs admin)' }
    $valueStores = @(
        'HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache',
        'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store'
    )
    foreach ($store in $valueStores) {
        foreach ($entry in (Get-RegistryValues $store).GetEnumerator()) {
            foreach ($needle in $needles) { if ($needle -and $entry.Key.IndexOf($needle, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $records += (Split-Path $store -Leaf) + ': ' + (Split-Path $entry.Key -Leaf); break } }
        }
    }
    try {
        $bamRoot = 'HKLM:\SYSTEM\CurrentControlSet\Services\bam\State\UserSettings'
        foreach ($sid in Get-ChildItem -LiteralPath $bamRoot -ErrorAction Stop) {
            foreach ($name in (Get-Item -LiteralPath $sid.PSPath).GetValueNames()) {
                foreach ($needle in $needles) { if ($needle -and $name.IndexOf($needle, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $records += 'BAM: ' + (Split-Path $name -Leaf); break } }
            }
        }
    } catch { $records += 'BAM: skipped (needs admin)' }
    try {
        foreach ($guid in Get-ChildItem -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist' -ErrorAction Stop) {
            $count = Join-Path $guid.PSPath 'Count'
            if (-not (Test-Path -LiteralPath $count)) { continue }
            foreach ($name in (Get-Item -LiteralPath $count).GetValueNames()) {
                $decoded = -join ($name.ToCharArray() | ForEach-Object {
                    $c = [int][char]$_
                    if ($c -ge 65 -and $c -le 90) { [char]((($c - 65 + 13) % 26) + 65) }
                    elseif ($c -ge 97 -and $c -le 122) { [char]((($c - 97 + 13) % 26) + 97) }
                    else { [char]$c } })
                foreach ($needle in $needles) { if ($needle -and $decoded.IndexOf($needle, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $records += 'UserAssist: ' + (Split-Path $decoded -Leaf); break } }
            }
        }
    } catch { }
    return ,$records
}

function ConvertTo-Table($object) {
    $table = @{}
    if ($null -eq $object) { return $table }
    foreach ($property in $object.PSObject.Properties) { $table[$property.Name] = $property.Value }
    return $table
}

if ($PSCmdlet.ParameterSetName -eq 'Save') {
    $snapshot = Get-Snapshot $Depth
    $json = $snapshot | ConvertTo-Json -Depth 6 -Compress
    $folder = Split-Path -Parent ([System.IO.Path]::GetFullPath($Save))
    if ($folder -and -not (Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }
    [System.IO.File]::WriteAllText([System.IO.Path]::GetFullPath($Save), $json, (New-Object System.Text.UTF8Encoding($false)))
    $count = 0; foreach ($l in $snapshot.Locations.Values) { $count += $l.Count }
    Write-Output ('Saved {0} entries ({1} folders skipped) to {2}' -f $count, $snapshot.Skipped, $Save)
    exit 0
}

$before = Get-Content -LiteralPath $Compare -Raw | ConvertFrom-Json
$after = Get-Snapshot $Depth
$exe = [System.IO.Path]::GetFullPath($Program)
$exeName = [System.IO.Path]::GetFileNameWithoutExtension($exe)
$product = ''
try { $product = (Get-Item -LiteralPath $exe).VersionInfo.ProductName } catch { }
$needles = @($exeName, $product, $Label) | Where-Object { $_ }
$attributedPattern = @($needles | ForEach-Object { [regex]::Escape($_) }) -join '|'

$report = [ordered]@{ Program = $exeName; BeforeUtc = $before.TakenUtc; AfterUtc = $after.TakenUtc; SkippedBefore = $before.Skipped; SkippedAfter = $after.Skipped; Attributed = @(); Unattributed = @(); FirewallRules = @(); Events = @(); OsRunRecords = @() }
foreach ($name in $after.Locations.Keys) {
    $property = $before.Locations.PSObject.Properties[$name]
    $old = ConvertTo-Table $(if ($property) { $property.Value } else { $null })
    $new = $after.Locations[$name]
    $isKeyStore = $name -like 'Crypto*' -or $name -like 'Cert:*'
    foreach ($key in $new.Keys) {
        $change = $null
        if (-not $old.ContainsKey($key)) { $change = 'added' }
        elseif ([string]$old[$key] -ne [string]$new[$key]) { $change = 'changed' }
        if ($change) {
            $line = '{0}: {1} {2}' -f $name, $change, $key
            if ($isKeyStore -or ($attributedPattern -and $key -match $attributedPattern)) { $report.Attributed += $line } elseif ($new[$key] -ne 'dir') { $report.Unattributed += $line }
        }
    }
    foreach ($key in $old.Keys) {
        if (-not $new.ContainsKey($key)) {
            $line = '{0}: removed {1}' -f $name, $key
            if ($isKeyStore -or ($attributedPattern -and $key -match $attributedPattern)) { $report.Attributed += $line } elseif ($old[$key] -ne 'dir') { $report.Unattributed += $line }
        }
    }
}
$report.FirewallRules = Get-FirewallRulesFor $exe
# PowerShell 7's ConvertFrom-Json already turns an ISO-8601 string into a DateTime; 5.1 leaves it a string.
$beforeTaken = $before.TakenUtc
if ($beforeTaken -isnot [DateTime]) { $beforeTaken = [DateTime]::Parse($beforeTaken, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind) }
$report.Events = Get-EventsFor $beforeTaken.ToUniversalTime() $needles
$report.OsRunRecords = Get-OsRunRecords $needles

$clean = ($report.Attributed.Count -eq 0) -and ($report.FirewallRules.Count -eq 0) -and ($report.Events.Count -eq 0)
$report.Clean = $clean
if ($Out) {
    [System.IO.File]::WriteAllText([System.IO.Path]::GetFullPath($Out), ($report | ConvertTo-Json -Depth 4), (New-Object System.Text.UTF8Encoding($false)))
}
Write-Output ('Attributed changes: {0}' -f $report.Attributed.Count)
$report.Attributed | ForEach-Object { Write-Output ('  ' + $_) }
Write-Output ('Firewall rules for the program: {0}' -f $report.FirewallRules.Count)
$report.FirewallRules | ForEach-Object { Write-Output ('  ' + $_) }
Write-Output ('Event-log entries naming the program: {0}' -f $report.Events.Count)
$report.Events | ForEach-Object { Write-Output ('  ' + $_) }
Write-Output ('OS run records (not app residue): {0}' -f $report.OsRunRecords.Count)
$report.OsRunRecords | ForEach-Object { Write-Output ('  ' + $_) }
Write-Output ('Unattributed changes (other processes; review): {0}' -f $report.Unattributed.Count)
Write-Output ('Folders skipped (access denied): before {0}, after {1}' -f $before.Skipped, $after.Skipped)
Write-Output ('Result: {0}' -f $(if ($clean) { 'CLEAN apart from OS run records' } else { 'TRACE FOUND' }))
if ($clean) { exit 0 } else { exit 1 }
