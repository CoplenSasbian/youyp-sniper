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
if exist "%SRC%mklnk.vbs" copy /y "%SRC%mklnk.vbs" "%DEST%\mklnk.vbs" >nul
if exist "%SRC%rmlnk.vbs" copy /y "%SRC%rmlnk.vbs" "%DEST%\rmlnk.vbs" >nul
if not exist "%DEST%\uuyp-sniper.exe" (
  echo ERROR: copy failed.
  pause
  exit /b 1
)
cscript //nologo "%DEST%\mklnk.vbs" "%DEST%"
echo Done.
echo Uninstall: Settings - Apps - YouypSniper, or run uninstall.bat.
if not defined INSTALL_DEST start "" "%DEST%\uuyp-sniper.exe"
endlocal
