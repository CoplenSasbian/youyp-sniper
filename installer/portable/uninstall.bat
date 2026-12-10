@echo off
setlocal
set "DEST=%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s=[Environment]::GetFolderPath('Programs'); Remove-Item -LiteralPath (Join-Path $s 'YouypSniper.lnk') -Force -ErrorAction SilentlyContinue; $d=[Environment]::GetFolderPath('Desktop'); Remove-Item -LiteralPath (Join-Path $d 'YouypSniper.lnk') -Force -ErrorAction SilentlyContinue; Remove-Item -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\YouypSniper' -Recurse -Force -ErrorAction SilentlyContinue"
echo Shortcuts and uninstall entry removed.
choice /c YN /m "Delete program and all data as well"
if errorlevel 2 goto :keep
cd /d "%TEMP%"
rd /s /q "%DEST%"
:keep
echo Done.
pause
endlocal
