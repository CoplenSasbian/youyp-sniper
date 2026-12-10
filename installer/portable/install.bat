@echo off
setlocal
if not defined INSTALL_DEST set "INSTALL_DEST=%LOCALAPPDATA%\Programs\YouypSniper"
set "DEST=%INSTALL_DEST%"
set "SRC=%~dp0"
echo Installing to "%DEST%"
if not exist "%DEST%" mkdir "%DEST%"
if not exist "%DEST%\data" mkdir "%DEST%\data"
copy /y "%SRC%uuyp-sniper.exe" "%DEST%\uuyp-sniper.exe" >nul
copy /y "%SRC%uuyp-sniper.dll" "%DEST%\uuyp-sniper.dll" >nul
copy /y "%SRC%uuyp-sniper.deps.json" "%DEST%\uuyp-sniper.deps.json" >nul
copy /y "%SRC%uuyp-sniper.runtimeconfig.json" "%DEST%\uuyp-sniper.runtimeconfig.json" >nul
copy /y "%SRC%Wpf.Ui.dll" "%DEST%\Wpf.Ui.dll" >nul
copy /y "%SRC%Wpf.Ui.Abstractions.dll" "%DEST%\Wpf.Ui.Abstractions.dll" >nul
if exist "%SRC%catalog.json" copy /y "%SRC%catalog.json" "%DEST%\data\catalog.json" >nul
if exist "%SRC%data\catalog.json" copy /y "%SRC%data\catalog.json" "%DEST%\data\catalog.json" >nul
if not exist "%DEST%\config.json" if exist "%SRC%config.json" copy /y "%SRC%config.json" "%DEST%\config.json" >nul
if exist "%SRC%uninstall.bat" copy /y "%SRC%uninstall.bat" "%DEST%\uninstall.bat" >nul
if exist "%SRC%mkshortcut.ps1" copy /y "%SRC%mkshortcut.ps1" "%DEST%\mkshortcut.ps1" >nul
if not exist "%DEST%\uuyp-sniper.exe" (
  echo ERROR: copy failed.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%DEST%\mkshortcut.ps1" "%DEST%"
echo Done.
echo Uninstall: Settings - Apps - YouypSniper, or run uninstall.bat in the install folder.
if not defined INSTALL_DEST start "" "%DEST%\uuyp-sniper.exe"
endlocal
