@echo off
rem Prototype of packaging\Remove.cmd (PRP 01 firewall-remove, PRP 21 starts from it).
rem Deletes ONLY the Windows Firewall rules whose program is the exe beside this file, after ONE UAC prompt.
rem Exit codes: 0 = done (rules deleted, or none matched), 1223 = UAC declined, 2 = elevation could not start,
rem anything else = netsh error or rules for the exe still present.
rem ASCII only, CRLF line endings.
setlocal
set "SPIKE_SELF=%~f0"
set "EXE=%~dp0NetworkTester.Spike.exe"
net session >nul 2>&1
if errorlevel 1 goto elevate
netsh advfirewall firewall delete rule name=all program="%EXE%" >nul
set "RC=%errorlevel%"
if not "%RC%"=="1" exit /b %RC%
rem netsh returns 1 for "No rules match" AND for every other failure: it means "nothing to delete" only when no
rem rule for the exe is left. Read-only check by program path (environment variables expanded, case-insensitive),
rem never by the localised rule name or netsh label.
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$e = [IO.Path]::GetFullPath($env:EXE); $left = @((New-Object -ComObject HNetCfg.FwPolicy2).Rules | Where-Object { $_.ApplicationName -and ([Environment]::ExpandEnvironmentVariables($_.ApplicationName) -ieq $e) }).Count; if ($left -eq 0) { exit 0 } else { exit 1 }"
exit /b %errorlevel%

:elevate
rem Only ERROR_CANCELLED (1223) from the shell is "UAC declined"; any other failure to start is exit code 2.
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$si = New-Object System.Diagnostics.ProcessStartInfo $env:ComSpec; $si.Arguments = '/c ' + ('\"' + $env:SPIKE_SELF + '\"'); $si.Verb = 'runas'; $si.UseShellExecute = $true; $si.WindowStyle = 'Hidden'; try { $p = [System.Diagnostics.Process]::Start($si); $p.WaitForExit(); exit $p.ExitCode } catch { $x = $_.Exception; while ($x -and -not ($x -is [System.ComponentModel.Win32Exception])) { $x = $x.InnerException }; if ($x -and $x.NativeErrorCode -eq 1223) { exit 1223 } else { exit 2 } }"
exit /b %errorlevel%
