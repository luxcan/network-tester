@echo off
rem Network Tester - Remove.cmd (PRP 21)
rem Deletes every Windows Firewall rule whose program is the NetworkTester.exe in this folder, and any leftover
rem temporary TLS key named NetworkTester-... in this user's key store. It never adds or changes a rule and touches
rem nothing else. Needs administrator approval once, and only when there is a rule to delete.
rem Works when NetworkTester.exe itself is gone: copy this file back to the original folder path and run it.
rem Exit codes: 0 = done, 1 = administrator approval was not given, 2 = something could not be removed,
rem 3 = this folder is on a network drive.
rem ASCII only, CRLF line endings. No parenthesised blocks: a folder path with ")" would close one early.
setlocal EnableExtensions DisableDelayedExpansion
set "NT_EXE=%~dp0NetworkTester.exe"
set "NT_SELF=%~f0"
set "NT_ELEVATED=%~1"
set "NT_KEYS=%~2"
set "NT_RC=0"
if /i "%NT_ELEVATED%"=="/elevated" goto rules

rem A network share cannot be an app folder, and an elevated prompt cannot see a mapped drive.
powershell.exe -NoProfile -NonInteractive -Command "if ($env:NT_EXE -like '\\*') { exit 3 }; $drive = $env:NT_EXE -replace '^([A-Za-z]:).*$', '$1'; $net = @(Get-CimInstance -ClassName Win32_LogicalDisk | Where-Object { $_.DeviceID -ieq $drive -and $_.DriveType -eq 4 }); if ($net.Count -gt 0) { exit 3 }; exit 0"
if errorlevel 3 goto network

rem The leftover key belongs to the signed-in user, so it is deleted here, BEFORE elevation: an administrator who
rem approves the prompt with other credentials would otherwise look in the wrong key store. Only when no
rem NetworkTester.exe is running, since a running app still uses its key and deletes it itself when it closes.
powershell.exe -NoProfile -NonInteractive -Command "if (@(Get-Process -Name NetworkTester -ErrorAction SilentlyContinue).Count -gt 0) { exit 254 }; $ksp = 'Microsoft Software Key Storage Provider'; $names = @(& certutil.exe -user -csp $ksp -key | ForEach-Object { $_.Trim() } | Where-Object { $_ -match '^NetworkTester-[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}$' } | Sort-Object -Unique); $n = 0; foreach ($k in $names) { & certutil.exe -user -csp $ksp -delkey $k | Out-Null; if ($LASTEXITCODE -ne 0) { exit 255 }; $n++ }; exit $n"
set "NT_KEYS=%errorlevel%"
if "%NT_KEYS%"=="254" set "NT_KEYS=running"
if "%NT_KEYS%"=="255" set "NT_KEYS=failed"

fltmc >nul 2>&1
if not errorlevel 1 goto rules
call :count NT_BEFORE
if "%NT_BEFORE%"=="0" goto nothingfound
goto elevate

:rules
echo Network Tester - removing Windows Firewall rules for:
echo   "%NT_EXE%"
if not exist "%NT_EXE%" echo   NetworkTester.exe is not in this folder - rules that point at this path are still removed.
call :count NT_BEFORE
if "%NT_BEFORE%"=="0" goto summary
rem RS-1: delete by program path, both directions, all profiles. The exit code is not trusted: netsh returns 1 for
rem "no match" and for every other failure, so the count afterwards decides.
netsh advfirewall firewall delete rule name=all program="%NT_EXE%" >nul 2>&1
goto summary

:nothingfound
echo Network Tester - removing Windows Firewall rules for:
echo   "%NT_EXE%"
if not exist "%NT_EXE%" echo   NetworkTester.exe is not in this folder - rules that point at this path are still removed.
goto summary

:summary
rem RS-4: a fresh query must find no local rule for this path; Group Policy rules are counted, never touched (RS-3).
call :count NT_LEFT
powershell.exe -NoProfile -NonInteractive -Command "$p = $env:NT_EXE; try { $m = @(Get-NetFirewallApplicationFilter -PolicyStore ActiveStore -ErrorAction Stop | Where-Object { ($_.Program -replace '^%%SystemDrive%%', $env:SystemDrive) -ieq $p } | Get-NetFirewallRule | Where-Object { $_.PolicyStoreSourceType -eq 'GroupPolicy' }); exit $m.Count } catch { exit 255 }"
set "NT_GPO=%errorlevel%"
if "%NT_LEFT%"=="255" goto unreadable
if not "%NT_LEFT%"=="0" goto left
if "%NT_BEFORE%"=="0" echo No Windows Firewall rules pointed at this NetworkTester.exe.
if "%NT_BEFORE%"=="1" echo Removed 1 Windows Firewall rule that pointed at this NetworkTester.exe.
if "%NT_BEFORE%"=="255" echo The Windows Firewall rules that pointed at this NetworkTester.exe were removed.
if not "%NT_BEFORE%"=="0" if not "%NT_BEFORE%"=="1" if not "%NT_BEFORE%"=="255" echo Removed %NT_BEFORE% Windows Firewall rules that pointed at this NetworkTester.exe.
goto policy

:unreadable
echo The Windows Firewall rules could not be read, so Remove.cmd cannot tell whether any for this NetworkTester.exe remain. Check Windows Defender Firewall - Advanced settings, Inbound Rules.
set "NT_RC=2"
goto policy

:left
echo %NT_LEFT% Windows Firewall rules for this NetworkTester.exe could not be removed. Remove them in Windows Defender Firewall - Advanced settings, Inbound Rules.
set "NT_RC=2"
goto policy

:policy
if "%NT_GPO%"=="255" echo Rules for it from IT policy - Group Policy - could not be counted.
if not "%NT_GPO%"=="0" if not "%NT_GPO%"=="255" echo %NT_GPO% rules for it come from IT policy - Group Policy - and are IT's to remove.
echo If another firewall product manages this PC, Network Tester added nothing there; any entry for it in IT's policy is IT's to remove.
if "%NT_KEYS%"=="running" echo NetworkTester.exe is running, so its temporary key in this user's key store was left alone; the app deletes it when it closes.
if "%NT_KEYS%"=="failed" echo A leftover Network Tester key in this user's key store could not be deleted. Close every NetworkTester.exe and run Remove.cmd again.
if "%NT_KEYS%"=="failed" set "NT_RC=2"
if "%NT_KEYS%"=="0" echo No leftover Network Tester key was in this user's key store.
if "%NT_KEYS%"=="1" echo Removed 1 leftover Network Tester key from this user's key store.
if not "%NT_KEYS%"=="" if not "%NT_KEYS%"=="running" if not "%NT_KEYS%"=="failed" if not "%NT_KEYS%"=="0" if not "%NT_KEYS%"=="1" echo Removed %NT_KEYS% leftover Network Tester keys from this user's key store.
rem QoS policies would be removed here once the DSCP check exists - Later, FEATURES 2.3.10.
if "%NT_RC%"=="0" echo Nothing of Network Tester remains outside this folder. You can now delete the folder.
goto finish

:elevate
echo Network Tester needs administrator approval once to delete its Windows Firewall rules.
powershell.exe -NoProfile -NonInteractive -Command "$q = [char]34; try { $p = Start-Process -FilePath $env:ComSpec -ArgumentList ('/d /c ' + $q + $q + $env:NT_SELF + $q + ' /elevated ' + $env:NT_KEYS + $q) -Verb RunAs -Wait -PassThru -ErrorAction Stop; exit $p.ExitCode } catch { exit 1 }"
set "NT_RC=%errorlevel%"
if "%NT_RC%"=="1" goto declined
exit /b %NT_RC%

:declined
echo Administrator approval was not given. Nothing was removed.
set "NT_RC=1"
goto finish

:network
echo This Remove.cmd is on a network drive. Network Tester never runs from one, and an administrator prompt cannot see it.
echo Copy the folder back to the local path it was used from and run Remove.cmd there. Nothing was removed.
set "NT_RC=3"
goto finish

:finish
rem Keeps a double-clicked window open; a script runs "Remove.cmd < nul" so pause returns at once.
pause
exit /b %NT_RC%

:count
rem Local Windows Firewall rules whose program is this exe: environment variables expanded, case-insensitive, never by
rem the localised rule name. Read-only; needs no administrator rights. 255 = the rules could not be read.
powershell.exe -NoProfile -NonInteractive -Command "$p = $env:NT_EXE; try { $m = @(Get-NetFirewallApplicationFilter -All -ErrorAction Stop | Where-Object { ($_.Program -replace '^%%SystemDrive%%', $env:SystemDrive) -ieq $p }); exit $m.Count } catch { exit 255 }"
set "%~1=%errorlevel%"
exit /b 0
