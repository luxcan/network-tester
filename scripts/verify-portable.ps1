#Requires -Version 7
<#
.SYNOPSIS
  Proves on a real extract of the portable zip that Network Tester writes nothing outside its folder (PRP 21).

.DESCRIPTION
  Usage:
    pwsh scripts/verify-portable.ps1 [-Zip <zip>] [-UpgradeZip <zip>] [-Keep] [-NoListen]

  Extracts the zip (default: the newest artifacts/NetworkTester-*-win-x64.zip) into artifacts/verify/<UTC time>,
  takes a trace snapshot (scripts/trace-snapshot.ps1), then: first start (data\ is created with the database and
  identity.key only), clean close, upgrade (everything but data\ deleted, the zip extracted again, identity and
  history kept), a forced kill (the one NetworkTester- key left in this user's key store), Remove.cmd, and the
  trace compare (no attributed write outside the folder, no firewall rule, no event naming the program).

  Interactive by default: the first start may raise the Windows Defender Firewall prompt (answer either way) and
  Remove.cmd asks for administrator approval once to delete the rules that prompt created. The person running the
  script answers both; the script never does.

  -NoListen is for a development PC whose firewall must not change. The script holds the default ports
  (TCP 47200, TCP 47201, UDP 47201) on 127.0.0.1, so the app cannot listen on the network: no firewall prompt, no
  rule, no administrator approval. Remove.cmd then runs only while the app is open (it leaves the running app's key
  alone and, with no rule to delete, needs no approval), and the leftover key after the kill is proven to go at the
  next start instead.

  Every path is derived from this script's folder; the working folder is never %TEMP%. ASCII only, CRLF.
#>
[CmdletBinding()]
param(
    [string] $Zip,
    [string] $UpgradeZip,
    [switch] $Keep,
    [switch] $NoListen
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$trace = Join-Path $PSScriptRoot 'trace-snapshot.ps1'
if (-not $Zip) {
    $newest = Get-ChildItem -LiteralPath (Join-Path $root 'artifacts') -Filter 'NetworkTester-*-win-x64.zip' -File -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    if (-not $newest) { throw 'No artifacts/NetworkTester-*-win-x64.zip found. Run pwsh scripts/package.ps1 first.' }
    $Zip = $newest.FullName
}
$Zip = (Resolve-Path -LiteralPath $Zip).Path
if (-not $UpgradeZip) { $UpgradeZip = $Zip }
$UpgradeZip = (Resolve-Path -LiteralPath $UpgradeZip).Path

$work = Join-Path $root ('artifacts/verify/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
$app = Join-Path $work 'NetworkTester'
$exe = Join-Path $app 'NetworkTester.exe'
$data = Join-Path $app 'data'
$db = Join-Path $data 'networktester.db'
$identity = Join-Path $data 'identity.key'
$allowedData = @('networktester.db', 'networktester.db-wal', 'networktester.db-shm', 'identity.key')
$keyPattern = '^NetworkTester-[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$'
$results = New-Object System.Collections.Generic.List[object]
$held = New-Object System.Collections.Generic.List[System.Net.Sockets.Socket]
$script:current = $null

function Add-Result([string] $step, [bool] $passed, [string] $detail) {
    $results.Add([pscustomobject]@{ Step = $step; Passed = $passed; Detail = $detail })
    $word = if ($passed) { 'PASS' } else { 'FAIL' }
    Write-Host ('{0}  {1}: {2}' -f $word, $step, $detail)
}

function Get-NetworkTesterKeyNames {
    $lines = & certutil.exe -user -csp 'Microsoft Software Key Storage Provider' -key
    if ($LASTEXITCODE -ne 0) { throw "certutil could not list this user's keys ($LASTEXITCODE)" }
    return ,@($lines | ForEach-Object { $_.Trim() } | Where-Object { $_ -match $keyPattern } | Sort-Object -Unique)
}

function Get-NewKeyNames([string[]] $before) {
    $all = Get-NetworkTesterKeyNames
    return ,@($all | Where-Object { $before -notcontains $_ })
}

function Get-LocalRuleCount([string] $program) {
    return @(Get-NetFirewallApplicationFilter -All | Where-Object { ($_.Program -replace '^%SystemDrive%', $env:SystemDrive) -ieq $program }).Count
}

function Get-DataNames {
    if (-not (Test-Path -LiteralPath $data)) { return ,@() }
    return ,@(Get-ChildItem -LiteralPath $data -Force | ForEach-Object { $_.Name } | Sort-Object)
}

function Lock-DefaultPorts {
    $loopback = [System.Net.IPAddress]::Loopback
    foreach ($spec in @(@(47200, 'Tcp'), @(47201, 'Tcp'), @(47201, 'Udp'))) {
        $type = if ($spec[1] -eq 'Tcp') { [System.Net.Sockets.SocketType]::Stream } else { [System.Net.Sockets.SocketType]::Dgram }
        $protocol = [System.Net.Sockets.ProtocolType]($spec[1])
        $socket = New-Object System.Net.Sockets.Socket([System.Net.Sockets.AddressFamily]::InterNetwork, $type, $protocol)
        $socket.ExclusiveAddressUse = $true
        $socket.Bind((New-Object System.Net.IPEndPoint($loopback, [int]$spec[0])))
        if ($spec[1] -eq 'Tcp') { $socket.Listen(1) }
        $held.Add($socket)
    }
}

function Test-ListensOnLoopbackOnly([int] $processId) {
    $tcp = @(Get-NetTCPConnection -OwningProcess $processId -State Listen -ErrorAction SilentlyContinue | ForEach-Object { $_.LocalAddress })
    # UDP: the data port only; a client socket on an ephemeral port listens for nothing.
    $udp = @(Get-NetUDPEndpoint -OwningProcess $processId -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in 47200, 47201 } | ForEach-Object { $_.LocalAddress })
    $open = @($tcp + $udp | Where-Object { $_ -ne '127.0.0.1' -and $_ -ne '::1' })
    return $open.Count -eq 0
}

function Start-App([string] $label) {
    $process = Start-Process -FilePath $exe -WorkingDirectory $app -PassThru
    $script:current = $process
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    while ([DateTime]::UtcNow -lt $deadline) {
        $process.Refresh()
        if ($process.HasExited) { break }
        if ($NoListen -and -not (Test-ListensOnLoopbackOnly $process.Id)) {
            Stop-App $process
            throw "$label : the app listens beyond loopback although -NoListen holds the ports. Stopped it."
        }
        if ((Test-Path -LiteralPath $db) -and (Test-Path -LiteralPath $identity) -and $process.MainWindowHandle -ne [IntPtr]::Zero) {
            Start-Sleep -Milliseconds 2000   # let the engine finish starting (and the key be created) before acting on it
            return $process
        }
        Start-Sleep -Milliseconds 500
    }
    $state = if ($process.HasExited) { "exited with code $($process.ExitCode)" } else { 'no window, database or identity.key after 60 s' }
    throw "$label : the app did not start ($state)."
}

function Stop-App([System.Diagnostics.Process] $process) {
    if ($process.HasExited) { return $process.ExitCode }
    [void]$process.CloseMainWindow()
    if (-not $process.WaitForExit(15000)) {
        Stop-Process -Id $process.Id -Force
        $process.WaitForExit()
        $script:current = $null
        return -1
    }
    $script:current = $null
    return $process.ExitCode
}

function Invoke-RemoveCmd([string] $removeCmd, [string] $logName) {
    $log = Join-Path $work $logName
    $arguments = '/d /c ""' + $removeCmd + '" < nul > "' + $log + '" 2>&1"'
    $process = Start-Process -FilePath $env:ComSpec -ArgumentList $arguments -Wait -PassThru -NoNewWindow
    $text = if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Raw } else { '' }
    return [pscustomobject]@{ ExitCode = $process.ExitCode; Output = $text }
}

function Test-NastyPathRemove([string] $label) {
    # Spaces, "&" and parentheses in the folder path (G6); no rule can point at this copy, so it never needs approval.
    $nasty = Join-Path $work 'Net (Test) & Co\NetworkTester'
    New-Item -ItemType Directory -Path $nasty -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $app 'Remove.cmd') -Destination $nasty
    $copyExe = Join-Path $nasty 'NetworkTester.exe'
    if ((Get-LocalRuleCount $copyExe) -ne 0) { Add-Result $label $false 'a firewall rule points at the copy; not run, so no administrator prompt'; return }
    $run = Invoke-RemoveCmd (Join-Path $nasty 'Remove.cmd') 'remove-nasty-path.log'
    $ok = $run.ExitCode -eq 0 -and $run.Output.Contains('No Windows Firewall rules pointed at this NetworkTester.exe.') -and $run.Output.Contains($copyExe)
    Add-Result $label $ok ('exit {0}; Remove.cmd alone in "{1}", NetworkTester.exe absent' -f $run.ExitCode, $nasty)
}

$started = [DateTime]::UtcNow
try {
    New-Item -ItemType Directory -Path $work -Force | Out-Null
    Write-Host "Working folder: $work"
    Write-Host 'Taking the "before" trace snapshot (a few minutes)...'
    & $trace -Save (Join-Path $work 'before.json')
    if ($LASTEXITCODE -ne 0) { throw "trace-snapshot -Save failed ($LASTEXITCODE)" }
    $keysBefore = Get-NetworkTesterKeyNames

    Expand-Archive -LiteralPath $Zip -DestinationPath $work
    Add-Result 'Extract' ((Test-Path -LiteralPath $exe) -and (Test-Path -LiteralPath (Join-Path $app 'Remove.cmd')) -and -not (Test-Path -LiteralPath $data)) "$Zip -> $app, no data folder yet"

    if ($NoListen) {
        Lock-DefaultPorts
        Write-Host 'NoListen: TCP 47200, TCP 47201 and UDP 47201 are held on 127.0.0.1; the app cannot listen on the network.'
    } else {
        Write-Host 'If Windows Defender Firewall asks about NetworkTester.exe, answer either way; Remove.cmd deletes the rules at the end.'
    }

    # 4-6. First start, data\ contents, clean close.
    $process = Start-App 'First start'
    $names = Get-DataNames
    $unexpected = @($names | Where-Object { $allowedData -notcontains $_ })
    Add-Result 'First start' ($names -contains 'networktester.db' -and $names -contains 'identity.key') ('data\ created beside the exe: {0}' -f ($names -join ', '))
    Add-Result 'data\ contents' ($unexpected.Count -eq 0) $(if ($unexpected.Count -eq 0) { 'only the database (+ -wal, -shm) and identity.key' } else { 'unexpected: ' + ($unexpected -join ', ') })
    $runKeys = Get-NewKeyNames $keysBefore
    Write-Host ('Temporary keys of this run in the key store while it runs: {0}' -f $runKeys.Count)
    $code = Stop-App $process
    $leftKeys = Get-NewKeyNames $keysBefore
    Add-Result 'Clean close' ($code -eq 0 -and $leftKeys.Count -eq 0) ("exit code $code; temporary keys left: $($leftKeys.Count)")

    $keyHash = (Get-FileHash -LiteralPath $identity -Algorithm SHA256).Hash
    $dbCreated = (Get-Item -LiteralPath $db).CreationTimeUtc
    $dbLength = (Get-Item -LiteralPath $db).Length

    # 7. Upgrade: everything except data\ is deleted (G17), the zip extracted again, start, close.
    Get-ChildItem -LiteralPath $app -Force | Where-Object { $_.Name -ne 'data' } | Remove-Item -Recurse -Force
    Expand-Archive -LiteralPath $UpgradeZip -DestinationPath $work -Force
    $process = Start-App 'Upgrade start'
    $code = Stop-App $process
    $sameKey = (Get-FileHash -LiteralPath $identity -Algorithm SHA256).Hash -eq $keyHash
    $sameDb = (Get-Item -LiteralPath $db).CreationTimeUtc -eq $dbCreated
    $grown = (Get-Item -LiteralPath $db).Length -ge $dbLength
    $noError = -not (Test-Path -LiteralPath (Join-Path $data 'startup-error.txt'))
    Add-Result 'Upgrade keeps identity and history' ($code -eq 0 -and $sameKey -and $sameDb -and $grown -and $noError) ("exit $code; identity.key unchanged: $sameKey; database creation time unchanged: $sameDb; length kept: $grown; no startup-error.txt: $noError")

    # Forced kill: TerminateProcess, as a crash or Task Manager would; the run's key stays in the key store.
    $process = Start-App 'Start before the kill'
    $runKeys = Get-NewKeyNames $keysBefore
    Stop-Process -Id $process.Id -Force
    $process.WaitForExit()
    $script:current = $null
    $leftKeys = Get-NewKeyNames $keysBefore
    Add-Result 'Forced kill leaves one key' ($leftKeys.Count -eq 1) ("keys while running: $($runKeys.Count); left after the kill: $($leftKeys.Count)")

    if ($NoListen) {
        # The next start deletes the leftover key by its known name; Remove.cmd runs while the app is open.
        $process = Start-App 'Next start after the kill'
        if ((Get-LocalRuleCount $exe) -eq 0) {
            $run = Invoke-RemoveCmd (Join-Path $app 'Remove.cmd') 'remove-while-running.log'
            $ok = $run.ExitCode -eq 0 -and $run.Output.Contains('NetworkTester.exe is running, so its temporary key') -and $run.Output.Contains('No Windows Firewall rules pointed at this NetworkTester.exe.')
            Add-Result 'Remove.cmd while the app runs' $ok ("exit $($run.ExitCode); key left to the app, no rule, no administrator prompt")
            Test-NastyPathRemove 'Remove.cmd from a path with spaces, & and parentheses'
        } else {
            Add-Result 'Remove.cmd while the app runs' $false 'a firewall rule exists for the exe; not run, so no administrator prompt'
        }
        $code = Stop-App $process
        $leftKeys = Get-NewKeyNames $keysBefore
        Add-Result 'Leftover key removed by the next start' ($code -eq 0 -and $leftKeys.Count -eq 0) ("exit $code; keys left: $($leftKeys.Count)")
    } else {
        # 8. Remove.cmd: deletes the leftover key as this user, then the rules after one administrator approval.
        Write-Host 'Running Remove.cmd: approve the administrator prompt if it appears, then press a key in its window.'
        $run = Invoke-RemoveCmd (Join-Path $app 'Remove.cmd') 'remove.log'
        $leftKeys = Get-NewKeyNames $keysBefore
        $rules = Get-LocalRuleCount $exe
        Add-Result 'Remove.cmd' ($run.ExitCode -eq 0 -and $leftKeys.Count -eq 0 -and $rules -eq 0) ("exit $($run.ExitCode); keys left: $($leftKeys.Count); firewall rules left: $rules")
        Test-NastyPathRemove 'Remove.cmd from a path with spaces, & and parentheses'
    }

    foreach ($socket in $held) { $socket.Close() }
    $held.Clear()

    # G1 / G16: no single-file extraction and no crash records in the window.
    $extracted = Test-Path -LiteralPath (Join-Path $env:TEMP '.net\NetworkTester')
    Add-Result 'No %TEMP%\.net extraction' (-not $extracted) $(if ($extracted) { '%TEMP%\.net\NetworkTester exists' } else { 'nothing under %TEMP%\.net for the app' })
    $crashes = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $started.ToLocalTime() } -ErrorAction SilentlyContinue |
        Where-Object { $_.ProviderName -in @('.NET Runtime', 'Application Error', 'Windows Error Reporting') -and $_.Message -match 'NetworkTester' })
    Add-Result 'No crash events' ($crashes.Count -eq 0) ("{0} .NET Runtime / Application Error / WER events naming the app" -f $crashes.Count)

    # 9. Trace compare.
    Write-Host 'Taking the "after" trace snapshot and comparing (a few minutes)...'
    & $trace -Compare (Join-Path $work 'before.json') -Program $exe -Out (Join-Path $work 'diff.json')
    Add-Result 'Trace' ($LASTEXITCODE -eq 0) 'no attributed write outside the folder, no firewall rule, no event naming the program (OS run records listed above are not app residue)'
} catch {
    Add-Result 'Script' $false $_.Exception.Message
} finally {
    if ($script:current -and -not $script:current.HasExited) { [void](Stop-App $script:current) }
    foreach ($socket in $held) { $socket.Close() }
}

$failed = @($results | Where-Object { -not $_.Passed })
Write-Host ''
Write-Host ('{0} of {1} steps passed.' -f ($results.Count - $failed.Count), $results.Count)
if ($failed.Count -eq 0 -and -not $Keep) {
    Remove-Item -LiteralPath $work -Recurse -Force
    Write-Host 'Result: PASS (working folder deleted)'
    exit 0
}
Write-Host ('Result: {0} (working folder kept: {1})' -f $(if ($failed.Count -eq 0) { 'PASS' } else { 'FAIL' }), $work)
if ($failed.Count -eq 0) { exit 0 } else { exit 1 }
