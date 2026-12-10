@echo off
setlocal
set "DEST=%~dp0"
if exist "%DEST%rmlnk.vbs" cscript //nologo "%DEST%rmlnk.vbs"
echo Shortcuts and uninstall entry removed.
choice /c YN /m "Delete program and all data as well"
if errorlevel 2 goto :keep
cd /d "%DEST%.."
rd /s /q "%DEST%"
:keep
echo Done.
pause
endlocal
